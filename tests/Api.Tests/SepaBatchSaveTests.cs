using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Collections;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;
using static ComunitApp.Api.Tests.SepaBatchSchemaTests;

namespace ComunitApp.Api.Tests;

public sealed class SepaBatchSaveTests
{
    private const string Creditor = "ES37000A00000000";
    private static readonly DateTimeOffset Today = new(2027, 3, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly SepaBatchQuery Query = new(Creditor, Start, new(2027, 2, 28), new(2027, 3, 10));

    private sealed class At(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static async Task<SepaBatchPreview> PreviewAsync(ContractDatabase fixture, Scope scope)
    {
        await using var db = fixture.Context();
        var outcome = await new SepaBatchPreviewRepository(db, new At(Today)).ReadAsync(scope.Community, scope.Admin, Query, default);
        Assert.Null(outcome.Error);
        return outcome.Value!;
    }

    private static SepaBatchInput Input(SepaBatchPreview preview, Guid? request = null, params SepaBatchRow[] rows) =>
        new(request ?? Guid.NewGuid(), Creditor, Query.From, Query.To, Query.CollectionDate, preview.ProfileVersion ?? 0,
            (rows.Length == 0 ? preview.Items : rows).Select(r =>
                new SepaBatchItemInput(r.Id, r.Property, r.Kind, r.Version, r.MandateId ?? Guid.Empty, r.Amount, r.PayerName)).ToArray());

    private static async Task<Outcome<SepaBatchDetail>> SaveAsync(ContractDatabase fixture, Scope scope, SepaBatchInput input,
        DateTimeOffset? now = null)
    {
        await using var db = fixture.Context();
        return await new SepaBatchRepository(db, new At(now ?? Today)).SaveAsync(scope.Community, scope.Admin, input, default);
    }

    private static async Task<Outcome<SepaBatchDetail>> CancelAsync(ContractDatabase fixture, Scope scope, Guid batch,
        int version, string reason)
    {
        await using var db = fixture.Context();
        return await new SepaBatchRepository(db, new At(Today)).CancelAsync(scope.Community, scope.Admin, batch, version, reason, default);
    }

    private static Task<long> CountAsync(NpgsqlConnection connection, string table, Guid community) =>
        ScalarAsync<long>(connection, $"SELECT count(*) FROM {table} WHERE community=$1", community);

    [PostgresFact]
    public async Task SavedDraftReservesTheReviewedReceiptsUntilItIsCancelled()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var review = await PreviewAsync(fixture, scope);
        Assert.Equal((2, 0, 1), (review.ReadyCount, review.BlockedCount, review.ProfileVersion));

        var input = Input(review);
        var saved = await SaveAsync(fixture, scope, input);
        Assert.Null(saved.Error);
        var batch = saved.Value!;
        Assert.Equal(("Draft", 1, 1, 2, review.Total), (batch.State, batch.Version, batch.ProfileVersion, batch.ItemCount, batch.Total));
        Assert.Equal(("Comunitat fictícia", Creditor, "Cobrament", "•••• 9033"),
            (batch.CreditorName, batch.CreditorIdentifier, batch.BankAccountName, batch.MaskedIban));
        Assert.Equal(review.Items.Select(r => (r.Id, r.Kind, r.Amount, r.PayerName)).OrderBy(r => r.Id),
            batch.Items.Select(l => (l.Id, l.Kind, l.Amount, l.PayerName)).OrderBy(l => l.Id));
        Assert.All(batch.Items, line => Assert.False(line.Released || line.Changed));

        // A lost response is recovered with the same key and content, even once the collection day has passed.
        var retry = await SaveAsync(fixture, scope, input, now: Today.AddDays(30));
        Assert.Equal(batch.Id, retry.Value!.Id);
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, input with { Items = input.Items!.Take(1).ToArray() })).Error);
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, input with { RequestId = Guid.NewGuid() })).Error);

        // Saving only reserves: the pending balance stays as it was.
        var reserved = await PreviewAsync(fixture, scope);
        Assert.Equal((0, 2), (reserved.ReadyCount, reserved.BlockedCount));
        Assert.All(reserved.Items, row => Assert.Equal(("reserved", batch.Id), (row.Blocker, row.ReservedBatch)));
        Assert.Equal(review.Items.Select(r => r.Amount), reserved.Items.Select(r => r.Amount));

        await using (var db = fixture.Context())
        {
            var list = (await new SepaBatchRepository(db, new At(Today)).ListAsync(scope.Community, scope.Admin, default)).Value!;
            Assert.Equal((batch.Id, "Draft", 2, review.Total), (list.Single().Id, list.Single().State, list.Single().ItemCount, list.Single().Total));
            var other = await SeedAsync(fixture);
            var repository = new SepaBatchRepository(db, new At(Today));
            Assert.Equal(Failure.NotFound, (await repository.ReadAsync(other.Community, other.Admin, batch.Id, default)).Error);
            Assert.Equal(Failure.NotFound, (await repository.ReadAsync(scope.Community, other.Admin, batch.Id, default)).Error);
            Assert.Empty((await repository.ListAsync(scope.Community, other.Admin, default)).Value!);
            Assert.Equal(Failure.NotFound,
                (await repository.CancelAsync(other.Community, other.Admin, batch.Id, 1, "Aliè", default)).Error);
        }

        Assert.Equal(Failure.Conflict, (await CancelAsync(fixture, scope, batch.Id, 2, "Versió inventada")).Error);
        var cancelled = (await CancelAsync(fixture, scope, batch.Id, 1, "Dates equivocades")).Value!;
        Assert.Equal(("Cancelled", 2, "Dates equivocades"), (cancelled.State, cancelled.Version, cancelled.CancellationReason));
        Assert.All(cancelled.Items, line => Assert.Equal((true, false), (line.Released, line.Changed)));
        Assert.Equal(cancelled.CancelledAt, (await CancelAsync(fixture, scope, batch.Id, 1, "Dates equivocades")).Value!.CancelledAt);
        Assert.Equal(Failure.Conflict, (await CancelAsync(fixture, scope, batch.Id, 1, "Un altre motiu")).Error);
        Assert.Equal(Failure.Conflict, (await CancelAsync(fixture, scope, batch.Id, 2, "Dates equivocades")).Error);

        // Released receipts are ready again; an unticked receipt simply stays out of the next draft.
        var again = await PreviewAsync(fixture, scope);
        Assert.Equal((2, 0), (again.ReadyCount, again.BlockedCount));
        var stale = again.Items[0] with { Amount = "1.00" };
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, Input(again, null, stale))).Error);
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, Input(again, null, again.Items[0] with { Version = 2 }))).Error);
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, Input(again, null, again.Items[0] with { PayerName = "Una altra persona" }))).Error);
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, Input(again, null, again.Items[0] with { MandateId = Guid.NewGuid() }))).Error);
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, Input(again, null, again.Items[0] with { Id = Guid.NewGuid() }))).Error);
        var partial = (await SaveAsync(fixture, scope, Input(again, null, again.Items[0]))).Value!;
        Assert.Equal(again.Items[0].Id, Assert.Single(partial.Items).Id);
        var remaining = await PreviewAsync(fixture, scope);
        Assert.Equal(("reserved", partial.Id), (remaining.Items[0].Blocker, remaining.Items[0].ReservedBatch));
        Assert.Equal((null, null), (remaining.Items[1].Blocker, remaining.Items[1].ReservedBatch));

        // A newer creditor profile makes the earlier review stale.
        await using var connection = await OpenAsync(fixture);
        await ExecuteAsync(connection, """
            INSERT INTO "SepaCreditorProfiles" ("CommunityId","Version","BankAccountId","CreditorName","CreditorIdentifier",
                "ProtectedIban","IbanEnding","CreatedBy","CreatedAt")
            SELECT "CommunityId",2,"BankAccountId",'Nom nou',"CreditorIdentifier","ProtectedIban","IbanEnding","CreatedBy",now()
            FROM "SepaCreditorProfiles" WHERE "CommunityId"=$1 AND "Version"=1
            """, scope.Community);
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, Input(remaining, null, remaining.Items[1]))).Error);
        var renewed = await PreviewAsync(fixture, scope);
        var second = (await SaveAsync(fixture, scope, Input(renewed, null, renewed.Items[1]))).Value!;
        Assert.Equal((2, "Nom nou"), (second.ProfileVersion, second.CreditorName));
        Assert.Equal("Comunitat fictícia", (await CancelAsync(fixture, scope, partial.Id, 1, "Revisió")).Value!.CreditorName);
    }

    [PostgresFact]
    public async Task ConcurrentSavesOfTheSameReceiptsKeepASingleDraft()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var review = await PreviewAsync(fixture, scope);

        var results = await Task.WhenAll(SaveAsync(fixture, scope, Input(review)), SaveAsync(fixture, scope, Input(review)));
        Assert.Single(results, result => result.Error is null);
        Assert.Single(results, result => result.Error == Failure.Conflict);
        await using var connection = await OpenAsync(fixture);
        Assert.Equal((1L, 1L, 2L), (await CountAsync(connection, "sepa_batches", scope.Community),
            await CountAsync(connection, "sepa_batch_events", scope.Community),
            await CountAsync(connection, "sepa_batch_lines", scope.Community)));
    }

    [PostgresFact]
    public async Task AFailedSaveLeavesNothingAndARevokedMandateInvalidatesTheReview()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        var review = await PreviewAsync(fixture, scope);
        await using var connection = await OpenAsync(fixture);

        await ExecuteAsync(connection, """
            CREATE FUNCTION fail_sepa_lines() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Simulated failure'; END $$;
            CREATE TRIGGER fail_sepa_lines BEFORE INSERT ON sepa_batch_lines FOR EACH ROW EXECUTE FUNCTION fail_sepa_lines();
            """);
        await Assert.ThrowsAsync<PostgresException>(() => SaveAsync(fixture, scope, Input(review)));
        Assert.Equal((0L, 0L, 0L), (await CountAsync(connection, "sepa_batches", scope.Community),
            await CountAsync(connection, "sepa_batch_events", scope.Community),
            await CountAsync(connection, "sepa_batch_lines", scope.Community)));
        await ExecuteAsync(connection, "DROP TRIGGER fail_sepa_lines ON sepa_batch_lines; DROP FUNCTION fail_sepa_lines();");

        var ordinary = review.Items.Single(r => r.Kind == SepaBatchService.Ordinary);
        var assessment = review.Items.Single(r => r.Kind == SepaBatchService.Assessment);
        var saved = (await SaveAsync(fixture, scope, Input(review, null, ordinary))).Value!;
        await ExecuteAsync(connection, """
            UPDATE "SepaMandates" SET "RevokedBy"=$2, "RevokedAt"=now(), "RevocationReason"='Baixa fictícia'
            WHERE "CommunityId"=$1 AND "Id"=$3
            """, scope.Community, scope.Admin, scope.Mandate);

        // The draft keeps its line but flags it, and the earlier review can no longer be saved.
        await using (var db = fixture.Context())
        {
            var detail = (await new SepaBatchRepository(db, new At(Today)).ReadAsync(scope.Community, scope.Admin, saved.Id, default)).Value!;
            Assert.Equal((false, true), (Assert.Single(detail.Items).Released, detail.Items[0].Changed));
        }
        Assert.Equal(Failure.Conflict, (await SaveAsync(fixture, scope, Input(review, null, assessment))).Error);
        Assert.Equal("missing", (await PreviewAsync(fixture, scope)).Items.Single(r => r.Kind == SepaBatchService.Assessment).Blocker);
    }

    [PostgresFact]
    public async Task AdministratorsSaveListReadAndCancelDraftsOverHttp()
    {
        const string password = "Fictional-batch!123";
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString)
            .ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new At(Today))));
        await using (var services = factory.Services.CreateAsyncScope())
        {
            var users = services.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = (await users.FindByIdAsync(scope.Admin.ToString()))!;
            admin.Email = admin.UserName = "batch-admin@example.test";
            admin.EmailConfirmed = true;
            admin.SecurityStamp = Guid.NewGuid().ToString("N");
            Assert.True((await users.UpdateAsync(admin)).Succeeded);
            Assert.True((await users.AddPasswordAsync(admin, password)).Succeeded);
            var resident = new ApplicationUser
            {
                Id = Guid.NewGuid(), Email = "batch-resident@example.test", UserName = "batch-resident@example.test",
                EmailConfirmed = true,
            };
            Assert.True((await users.CreateAsync(resident, password)).Succeeded);
            var db = services.ServiceProvider.GetRequiredService<CommunityDbContext>();
            db.CommunityMemberships.Add(MembershipFixtures.Create(db, scope.Community, resident.Id));
            await db.SaveChangesAsync();
        }

        using var adminClient = await LoginAsync(factory, "batch-admin@example.test", password);
        using var residentClient = await LoginAsync(factory, "batch-resident@example.test", password);
        var root = $"/api/communities/{scope.Community}/sepa-batches";
        var review = await PreviewAsync(fixture, scope);
        var input = Input(review);

        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync(root, input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(residentClient, root, input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await residentClient.GetAsync(root)).StatusCode);
        await AssertInvalidAsync(adminClient, root, input with { Items = [] }, "items", "sepa.batch.empty");
        await AssertInvalidAsync(adminClient, root, input with { Items = [input.Items![0], input.Items[0]] }, "items", "sepa.batch.items.invalid");
        await AssertInvalidAsync(adminClient, root, input with { Items = [input.Items![0] with { Amount = "0" }] }, "items", "sepa.batch.items.invalid");
        await AssertInvalidAsync(adminClient, root, input with { ProfileVersion = 0 }, "profileVersion", "sepa.batch.profile.required");
        await AssertInvalidAsync(adminClient, root, input with { RequestId = Guid.Empty }, "requestId", "sepa.batch.requestId.invalid");
        await AssertInvalidAsync(adminClient, root, input with { CollectionDate = new(2027, 2, 27) }, "dates", "sepa.batch.dates.invalid");

        using var created = await SendAsync(adminClient, root, input);
        created.EnsureSuccessStatusCode();
        Assert.True(created.Headers.CacheControl!.NoStore);
        var json = await created.Content.ReadAsStringAsync();
        Assert.DoesNotContain("ProtectedIban", json, StringComparison.OrdinalIgnoreCase);
        var batch = JsonDocument.Parse(json).RootElement;
        var id = batch.GetProperty("id").GetGuid();
        Assert.Equal(("Draft", 2, "•••• 9033"), (batch.GetProperty("state").GetString(),
            batch.GetProperty("itemCount").GetInt32(), batch.GetProperty("maskedIban").GetString()));
        using (var retry = await SendAsync(adminClient, root, input))
            Assert.Equal(json, await retry.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, root, input with { RequestId = Guid.NewGuid() })).StatusCode);

        var list = await adminClient.GetFromJsonAsync<JsonElement>(root);
        Assert.Equal(id, list.EnumerateArray().Single().GetProperty("id").GetGuid());
        Assert.Equal(json, await adminClient.GetStringAsync($"{root}/{id}"));
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.GetAsync($"{root}/{Guid.NewGuid()}")).StatusCode);

        var cancel = $"{root}/{id}/cancellations";
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.PostAsJsonAsync(cancel, new { version = 1, reason = "Motiu" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(residentClient, cancel, new { version = 1, reason = "Motiu" })).StatusCode);
        await AssertInvalidAsync(adminClient, cancel, new { version = 1, reason = "  " }, "reason", "sepa.batch.cancellation.reason.invalid");
        using var cancelled = await SendAsync(adminClient, cancel, new { version = 1, reason = " Error de dates " });
        cancelled.EnsureSuccessStatusCode();
        var state = await cancelled.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("Cancelled", 2, "Error de dates"), (state.GetProperty("state").GetString(),
            state.GetProperty("version").GetInt32(), state.GetProperty("cancellationReason").GetString()));
        Assert.All(state.GetProperty("items").EnumerateArray(), line => Assert.True(line.GetProperty("released").GetBoolean()));
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(adminClient, cancel, new { version = 2, reason = "Una altra" })).StatusCode);
    }

    private static async Task AssertInvalidAsync(HttpClient client, string path, object body, string key, string code)
    {
        using var response = await SendAsync(client, path, body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(code, problem.GetProperty("errors").GetProperty(key)[0].GetString());
    }

    private static async Task<HttpClient> LoginAsync(WebApplicationFactory<Program> factory, string email, string password)
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var login = await SendAsync(client, "/api/session/login", new { email, password });
        login.EnsureSuccessStatusCode();
        return client;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string path, object body)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/session/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        return await client.SendAsync(request);
    }
}
