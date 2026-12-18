using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Banking;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Collections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static ComunitApp.Api.Tests.SepaBatchSchemaTests;

namespace ComunitApp.Api.Tests;

// Bank presentation terms per collection account: versioned, isolated per community and a simulation until confirmed.
public sealed class CollectionScheduleRepositoryTests
{
    // Tuesday 2 February 2027, 11:30 in Madrid.
    private static readonly DateTimeOffset Now = new(2027, 2, 2, 10, 30, 0, TimeSpan.Zero);
    private static readonly SaveCollectionSchedule Terms =
        new(0, 2, 1, new TimeOnly(12, 0), "Europe/Madrid", CollectionCalendars.Target, 2, null);

    private sealed class At(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class SignedIn(Guid id) : ICurrentAccount
    {
        public Guid? UserId => id;
        public bool IsAuthenticated => true;
        public Task<Account?> GetAsync(CancellationToken ct) => Task.FromResult<Account?>(new(id, false));
    }

    private static CollectionScheduleService Service(CommunityDbContext db, Guid actor) =>
        new(new SignedIn(actor), new CollectionScheduleRepository(db), new At(Now));

    private static async Task<Guid> AccountAsync(ContractDatabase fixture, Guid community, string name = "Cobrament")
    {
        await using var db = fixture.Context();
        return await db.BankAccounts.Where(b => b.CommunityId == community && b.Name == name).Select(b => b.Id).SingleAsync();
    }

    private static async Task<Outcome<int>> SaveAsync(ContractDatabase fixture, Guid community, Guid account,
        SaveCollectionSchedule input, Guid actor)
    {
        await using var db = fixture.Context();
        return await Service(db, actor).SaveAsync(community, account, input, default);
    }

    private static async Task<Outcome<CollectionScheduleView>> GetAsync(ContractDatabase fixture, Guid community, Guid account,
        Guid actor, DateOnly? date = null)
    {
        await using var db = fixture.Context();
        return await Service(db, actor).GetAsync(community, account, date, default);
    }

    [PostgresFact]
    public async Task AdministratorsKeepVersionedTermsAndSeeTheComputedDeadline()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var account = await AccountAsync(fixture, scope.Community);
        var reserve = await AccountAsync(fixture, scope.Community, "Reserva");

        var empty = (await GetAsync(fixture, scope.Community, account, scope.Admin)).Value!;
        Assert.Equal((0, (CollectionScheduleTerms?)null, (CollectionScheduleCheck?)null), (empty.Version, empty.Terms, empty.Check));

        foreach (var (input, field, code) in new (SaveCollectionSchedule, string, string)[]
        {
            (Terms with { LeadBusinessDays = 16 }, "leadBusinessDays", "sepa.schedule.lead.invalid"),
            (Terms with { SafetyBusinessDays = -1 }, "safetyBusinessDays", "sepa.schedule.safety.invalid"),
            (Terms with { Cutoff = new TimeOnly(12, 0, 30) }, "cutoff", "sepa.schedule.cutoff.invalid"),
            (Terms with { TimeZoneId = "Mars/Olympus" }, "timeZoneId", "sepa.schedule.timeZone.invalid"),
            (Terms with { Calendar = "Bbva" }, "calendar", "sepa.schedule.calendar.invalid"),
            (Terms with { Signatures = 0 }, "signatures", "sepa.schedule.signatures.invalid"),
            (Terms with { ConfirmationReference = new string('x', 201) }, "confirmationReference", "sepa.schedule.confirmation.invalid"),
        })
            Assert.Equal(code, (await SaveAsync(fixture, scope.Community, account, input, scope.Admin)).ValidationErrors![field][0]);

        Assert.Equal(1, (await SaveAsync(fixture, scope.Community, account, Terms with { ConfirmationReference = "  " }, scope.Admin)).Value);
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope.Community, account, Terms, scope.Admin)).Error);

        // Before the 12:00 cutoff, Friday 5 February is still on time; Thursday 4 is late.
        var simulated = (await GetAsync(fixture, scope.Community, account, scope.Admin, new DateOnly(2027, 2, 4))).Value!;
        Assert.Equal(1, simulated.Version);
        Assert.False(simulated.Terms!.Confirmed);
        Assert.Equal((2, 1, new TimeOnly(12, 0), "Europe/Madrid", "Target", 2, scope.Admin),
            (simulated.Terms.LeadBusinessDays, simulated.Terms.SafetyBusinessDays, simulated.Terms.Cutoff,
                simulated.Terms.TimeZoneId, simulated.Terms.Calendar, simulated.Terms.Signatures, simulated.Terms.UpdatedBy));
        Assert.Equal(new DateOnly(2027, 2, 5), simulated.Check!.EarliestCollectionDate);
        Assert.Equal((true, true, new DateTimeOffset(2027, 2, 1, 11, 0, 0, TimeSpan.Zero)),
            (simulated.Check.Late, simulated.Check.BusinessDay, simulated.Check.Deadline!.Value.ToUniversalTime()));
        var weekend = (await GetAsync(fixture, scope.Community, account, scope.Admin, new DateOnly(2027, 2, 6))).Value!.Check!;
        Assert.Equal((false, false), (weekend.BusinessDay, weekend.Late));

        Assert.Equal(2, (await SaveAsync(fixture, scope.Community, account,
            Terms with { ExpectedVersion = 1, LeadBusinessDays = 1, ConfirmationReference = " Correu del banc 12/01 " }, scope.Admin)).Value);
        var confirmed = (await GetAsync(fixture, scope.Community, account, scope.Admin)).Value!;
        Assert.Equal((2, true, "Correu del banc 12/01", 1), (confirmed.Version, confirmed.Terms!.Confirmed,
            confirmed.Terms.ConfirmationReference, confirmed.Terms.LeadBusinessDays));
        Assert.Null(confirmed.Check!.CollectionDate);

        // Each account keeps its own versions.
        Assert.Equal(0, (await GetAsync(fixture, scope.Community, reserve, scope.Admin)).Value!.Version);
        Assert.Equal(1, (await SaveAsync(fixture, scope.Community, reserve, Terms, scope.Admin)).Value);

        // The history cannot be rewritten or extended out of order, even bypassing the service.
        await using var connection = await OpenAsync(fixture);
        Assert.Equal("23514", await StateAsync(() => ExecuteAsync(connection,
            "UPDATE sepa_bank_schedules SET lead_days=0 WHERE community=$1", scope.Community)));
        Assert.Equal("23514", await StateAsync(() => ExecuteAsync(connection,
            "DELETE FROM sepa_bank_schedules WHERE community=$1", scope.Community)));
        Assert.Equal("23514", await StateAsync(() => ExecuteAsync(connection, """
            INSERT INTO sepa_bank_schedules(community,account,version,lead_days,safety_days,cutoff,time_zone,calendar,signatures,actor)
            VALUES ($1,$2,5,1,0,'12:00','Europe/Madrid','Target',1,$3)
            """, scope.Community, account, scope.Admin)));
        Assert.Equal(3L, await ScalarAsync<long>(connection, "SELECT count(*) FROM sepa_bank_schedules WHERE community=$1", scope.Community));
    }

    // M4: a bank confirmation belongs to the terms it was given for; it is never carried over to new contractual terms.
    [PostgresFact]
    public async Task ChangedContractualTermsDoNotInheritTheBankConfirmation()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var account = await AccountAsync(fixture, scope.Community);
        var confirmed = Terms with { ConfirmationReference = "Correu del banc 1" };
        Assert.Equal(1, (await SaveAsync(fixture, scope.Community, account, confirmed, scope.Admin)).Value);

        var next = confirmed with { ExpectedVersion = 1 };
        foreach (var changed in new[]
        {
            next with { LeadBusinessDays = 3 },
            next with { LeadBusinessDays = 3, ConfirmationReference = "  Correu del banc 1 " },
            next with { Cutoff = new TimeOnly(13, 0) },
            next with { TimeZoneId = "Europe/Lisbon" },
            next with { Calendar = CollectionCalendars.Weekdays },
            next with { Signatures = 1 },
        })
            Assert.Equal("sepa.schedule.confirmation.inherited", (await SaveAsync(fixture, scope.Community, account,
                changed, scope.Admin)).ValidationErrors!["confirmationReference"][0]);

        // The internal safety margin is not a bank term, and the same terms may be saved again with their confirmation.
        Assert.Equal(2, (await SaveAsync(fixture, scope.Community, account, next with { SafetyBusinessDays = 3 }, scope.Admin)).Value);
        Assert.Equal(3, (await SaveAsync(fixture, scope.Community, account,
            next with { ExpectedVersion = 2, SafetyBusinessDays = 3 }, scope.Admin)).Value);
        Assert.Equal(4, (await SaveAsync(fixture, scope.Community, account,
            next with { ExpectedVersion = 3, LeadBusinessDays = 3, ConfirmationReference = null }, scope.Admin)).Value);
        var simulated = (await GetAsync(fixture, scope.Community, account, scope.Admin)).Value!;
        Assert.Equal((4, false, 3), (simulated.Version, simulated.Terms!.Confirmed, simulated.Terms.LeadBusinessDays));
        Assert.Equal(5, (await SaveAsync(fixture, scope.Community, account,
            next with { ExpectedVersion = 4, LeadBusinessDays = 3, ConfirmationReference = "Correu del banc 2" }, scope.Admin)).Value);
        Assert.True((await GetAsync(fixture, scope.Community, account, scope.Admin)).Value!.Terms!.Confirmed);
    }

    [PostgresFact]
    public async Task OtherCommunitiesAndRevokedAdministratorsCannotReadOrChangeTheTerms()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var other = await SeedAsync(fixture);
        var account = await AccountAsync(fixture, scope.Community);
        var foreign = await AccountAsync(fixture, other.Community);

        Assert.Equal(Failure.NotFound, (await GetAsync(fixture, scope.Community, account, other.Admin)).Error);
        Assert.Equal(Failure.NotFound, (await GetAsync(fixture, scope.Community, foreign, scope.Admin)).Error);
        Assert.Equal(Failure.NotFound, (await SaveAsync(fixture, scope.Community, account, Terms, other.Admin)).Error);
        Assert.Equal(Failure.NotFound, (await SaveAsync(fixture, scope.Community, foreign, Terms, scope.Admin)).Error);

        var revoked = await SepaBatchSaveTests.RevokeWhileWritingAsync(fixture, scope,
            () => SaveAsync(fixture, scope.Community, account, Terms, scope.Admin));
        Assert.Equal(Failure.NotFound, revoked.Error);
        await using var connection = await OpenAsync(fixture);
        Assert.Equal(0L, await ScalarAsync<long>(connection, "SELECT count(*) FROM sepa_bank_schedules"));
    }

    [PostgresFact]
    public async Task AdministratorsReadAndSaveTheTermsOverHttp()
    {
        const string password = "Fictional-batch!123";
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var account = await AccountAsync(fixture, scope.Community);
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString));
        await SepaBatchSaveTests.CreateUsersAsync(factory, scope, password);
        using var admin = await SepaBatchSaveTests.LoginAsync(factory, "batch-admin@example.test", password);
        using var resident = await SepaBatchSaveTests.LoginAsync(factory, "batch-resident@example.test", password);
        var path = $"/api/communities/{scope.Community}/sepa-settings/schedules/{account}";

        Assert.Equal(HttpStatusCode.NotFound, (await resident.GetAsync(path)).StatusCode);
        using (var empty = await admin.GetAsync(path))
        {
            empty.EnsureSuccessStatusCode();
            Assert.True(empty.Headers.CacheControl!.NoStore);
            var body = await empty.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal((0, JsonValueKind.Null), (body.GetProperty("version").GetInt32(), body.GetProperty("terms").ValueKind));
        }

        var input = new
        {
            expectedVersion = 0, leadBusinessDays = 2, safetyBusinessDays = 1, cutoff = "12:00:00", timeZoneId = "Europe/Madrid",
            calendar = "Target", signatures = 2, confirmationReference = (string?)null,
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(path, input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PutAsync(resident, path, input)).StatusCode);
        using (var invalid = await PutAsync(admin, path, input with { calendar = "Bbva" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            var problem = await invalid.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("sepa.schedule.calendar.invalid", problem.GetProperty("errors").GetProperty("calendar")[0].GetString());
        }
        using (var saved = await PutAsync(admin, path, input))
        {
            saved.EnsureSuccessStatusCode();
            Assert.Equal(1, await saved.Content.ReadFromJsonAsync<int>());
        }
        Assert.Equal(HttpStatusCode.Conflict, (await PutAsync(admin, path, input)).StatusCode);

        var view = await admin.GetFromJsonAsync<JsonElement>(path + "?collectionDate=2030-02-05");
        Assert.Equal("12:00:00", view.GetProperty("terms").GetProperty("cutoff").GetString());
        Assert.False(view.GetProperty("terms").GetProperty("confirmed").GetBoolean());
        Assert.Equal("2030-02-05", view.GetProperty("check").GetProperty("collectionDate").GetString());
        Assert.False(view.GetProperty("check").GetProperty("late").GetBoolean());
    }

    private static async Task<HttpResponseMessage> PutAsync(HttpClient client, string path, object body)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/session/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        return await client.SendAsync(request);
    }
}
