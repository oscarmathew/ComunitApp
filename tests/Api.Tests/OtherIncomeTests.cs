using System.Net;
using System.Net.Http.Json;

using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Banking;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Finance;
using ComunitApp.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using static ComunitApp.Api.Tests.SepaBatchSchemaTests;
using static ComunitApp.Api.Tests.SepaBatchSaveTests;

namespace ComunitApp.Api.Tests;

public sealed class OtherIncomeTests
{
    private sealed class Current(Guid actor) : ICurrentAccount
    {
        public Guid? UserId => actor;
        public bool IsAuthenticated => true;
        public Task<Account?> GetAsync(CancellationToken ct) => Task.FromResult<Account?>(null);
    }
    private sealed class At : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2028, 2, 1, 10, 0, 0, TimeSpan.Zero);
    }
    private static OtherIncomeService Service(CommunityDbContext db, Guid actor) => new(new Current(actor), new OtherIncomeRepository(db));

    [PostgresFact]
    public async Task MixedIncomePreservesReceiptBalancesSharedAvailabilityAuditAndClosedYearExport()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        await using var db = fixture.Context();
        var bank = await db.BankAccounts.SingleAsync(b => b.CommunityId == scope.Community && b.Name == "Cobrament");
        var key = await CollectionFixtures.ImportAsync(db, bank, "150.00", "Ingrés fictici");
        var receipts = new CollectionRepository(db);
        var payment = new PaymentInput(Guid.NewGuid(), 0, [new(scope.Assessment, scope.Property, "Assessment", 1, "100.00", "100.00")]);
        Assert.Null((await receipts.AllocateAsync(key, scope.Admin, payment, default)).Error);
        var service = Service(db, scope.Admin);
        var read = (await service.ReviewAsync(key, default)).Value!;
        Assert.Equal(("50.00", 1), (read.Available, read.Revision));
        var input = new OtherIncomeInput(Guid.NewGuid(), read.Revision, "50.00", read.Available, "Motiu fictici", true);
        Assert.Equal(Failure.Invalid, (await service.RecordAsync(key, input with { Confirmed = false }, default)).Error);
        Assert.Equal(Failure.Invalid, (await service.RecordAsync(key, input with { Amount = "0.00" }, default)).Error);
        Assert.Equal(Failure.Invalid, (await service.RecordAsync(key, input with { Amount = "50.001" }, default)).Error);
        Assert.Equal(Failure.Invalid, (await service.RecordAsync(key, input with { Reason = " " }, default)).Error);
        Assert.Equal(Failure.Conflict, (await service.RecordAsync(key, input with { Available = "60.00" }, default)).Error);
        Assert.Equal(Failure.NotFound, (await Service(db, Guid.NewGuid()).ReviewAsync(key, default)).Error);
        var foreign = await SeedAsync(fixture);
        Assert.Equal(Failure.NotFound, (await service.RecordAsync(key with { Community = foreign.Community }, input, default)).Error);
        Assert.Null((await service.RecordAsync(key, input, default)).Error);
        Assert.Null((await service.RecordAsync(key, input, default)).Error);
        Assert.Equal(Failure.Conflict, (await service.RecordAsync(key, input with { Reason = "Altre" }, default)).Error);
        var full = (await service.ReviewAsync(key, default)).Value!;
        Assert.Equal(("0.00", 2, 1), (full.Available, full.Revision, full.History.Count));
        Assert.Equal(scope.Admin, full.History[0].Actor);
        Assert.Equal("0.00", (await receipts.CandidatesAsync(key, scope.Admin, new(), default)).Value!.Available);
        var register = await db.Database.SqlQuery<string>($"""
            SELECT (remaining+0.00)::text AS "Value" FROM receipt_balances
            WHERE community={scope.Community} AND id={scope.Assessment}
            """).SingleAsync();
        Assert.Equal("0.00", register);
        var treasury = new TreasuryRepository(db, new At());
        var account = (await treasury.ListAsync(scope.Community, scope.Admin, new(), default)).Value!.Items.Single(a => a.Id == bank.Id);
        Assert.Equal(("150.00", "50.00", 0), (account.Net, account.OtherIncome, account.Pending));
        var originalAvailable = (await receipts.CandidatesAsync(key, scope.Admin, new(), default)).Value!.Available;
        Assert.Equal(Failure.Conflict, (await receipts.AllocateAsync(key, scope.Admin,
            payment with { RequestId = Guid.NewGuid(), Revision = 1 }, default)).Error);
        Assert.Equal(originalAvailable, (await service.ReviewAsync(key, default)).Value!.Available);

        // A reversal returns only the unreceipted part and is idempotent.
        Assert.Null((await service.ReverseAsync(key, input.RequestId, new("Error fictici"), default)).Error);
        Assert.Null((await service.ReverseAsync(key, input.RequestId, new("Error fictici"), default)).Error);
        Assert.Equal(Failure.Conflict, (await service.ReverseAsync(key, input.RequestId, new("Un altre motiu"), default)).Error);
        read = (await service.ReviewAsync(key, default)).Value!;
        Assert.Equal(("50.00", 3, 1), (read.Available, read.Revision, read.History.Count));
        Assert.NotNull(read.History[0].ReversedAt);
        var reversedId = input.RequestId;
        Assert.Equal(FinancialWriteStatus.Conflict, (await new StatementRepository(db).DeleteAsync(
            key.Community, key.Batch, scope.Admin, DateTimeOffset.UtcNow, default)).Status);
        input = input with { RequestId = Guid.NewGuid(), Revision = 3 };
        Assert.Null((await service.RecordAsync(key, input, default)).Error);

        var years = new YearEndRepository(db, new At());
        var year = new DateOnly(2027, 1, 1);
        var before = (await years.ReviewAsync(scope.Community, scope.Admin, year, default))!;
        Assert.Equal("50.00", before.Totals.OtherIncome);
        foreach (var b in await db.BankAccounts.Where(b => b.CommunityId == scope.Community).ToListAsync())
            Assert.Null((await treasury.ConfirmAsync(scope.Community, b.Id, scope.Admin, new(2027, 12, 31), b.Id == bank.Id ? 150m : 0m, 0, default)).Error);
        before = (await years.ReviewAsync(scope.Community, scope.Admin, year, default))!;
        Assert.True(before.CanClose);
        Assert.Null((await years.CloseAsync(scope.Community, scope.Admin, year,
            new(Guid.NewGuid(), before.Fingerprint, "Acta fictícia", true), default)).Error);
        var export = (await years.ExportAsync(scope.Community, scope.Admin, year, default))!;
        Assert.Equal("50.00", export.Review.Totals.OtherIncome);
        Assert.Equal((input.RequestId, "50.00"), (Assert.Single(export.OtherIncomes!).Id, export.OtherIncomes![0].Amount));
        var files = CsvZip.Read(new YearEndExportWriter().Write(export));
        Assert.Equal("50,00", files["resum.csv"].Single(r => r[0] == "Altres ingressos (EUR)")[1]);
        Assert.Equal(2, files["altres-ingressos.csv"].Count);
        Assert.DoesNotContain(files.Values.SelectMany(x => x).SelectMany(x => x), x => x.Contains("Motiu fictici"));
        Assert.Equal(3, export.Trace.Count(t => t.Kind == "OtherIncome"));
        Assert.Null((await service.ReverseAsync(key, reversedId, new("Error fictici"), default)).Error);
        await Assert.ThrowsAsync<PostgresException>(() => service.ReverseAsync(key, input.RequestId, new("Després del tancament"), default));
        Assert.Equal("50.00", (await years.ReviewAsync(scope.Community, scope.Admin, year, default))!.Totals.OtherIncome);
    }

    [PostgresFact]
    public async Task ConcurrentIncomeCommandsCannotSpendTheSameBalanceAndEvidenceRemainsImmutable()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        await using var db = fixture.Context();
        var bank = await db.BankAccounts.SingleAsync(b => b.CommunityId == scope.Community && b.Name == "Cobrament");
        var key = await CollectionFixtures.ImportAsync(db, bank, "50.00", "Repetit");
        await CollectionFixtures.ImportAsync(db, bank, "50.00", "Repetit");
        var service = Service(db, scope.Admin);
        Assert.True((await service.ReviewAsync(key, default)).Value!.Duplicate);
        var input = new OtherIncomeInput(Guid.NewGuid(), 0, "50.00", "50.00", "Prova", true);
        Assert.Equal(Failure.Conflict, (await service.RecordAsync(key, input, default)).Error);
        input = input with { AcknowledgeDuplicate = true };
        async Task<Outcome<Guid>> Save(Guid id)
        {
            await using var ctx = fixture.Context();
            return await Service(ctx, scope.Admin).RecordAsync(key, input with { RequestId = id }, default);
        }
        var results = await Task.WhenAll(Save(input.RequestId), Save(Guid.NewGuid()));
        Assert.Single(results, r => r.Error is null);
        Assert.Single(results, r => r.Error == Failure.Conflict);
        var income = Assert.Single((await service.ReviewAsync(key, default)).Value!.History);
        Assert.Equal("0.00", (await service.ReviewAsync(key, default)).Value!.Available);
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE other_incomes SET reason='Canvi' WHERE community={scope.Community}"));
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM other_incomes WHERE community={scope.Community}"));

        // Even a fully reversed classification prevents erasing its source evidence.
        Assert.Null((await service.ReverseAsync(key, income.Id, new("Error fictici"), default)).Error);
        Assert.Equal("50.00", (await service.ReviewAsync(key, default)).Value!.Available);
        Assert.Equal(FinancialWriteStatus.Conflict, (await new StatementRepository(db).DeleteAsync(
            key.Community, key.Batch, scope.Admin, DateTimeOffset.UtcNow, default)).Status);

        // Revocation closes reads, writes and idempotent replays.
        await using var connection = await OpenAsync(fixture);
        await SetAdministratorAsync(connection, scope, false);
        Assert.Equal(Failure.NotFound, (await service.ReviewAsync(key, default)).Error);
        Assert.Equal(Failure.NotFound, (await service.RecordAsync(key, input, default)).Error);
        Assert.Equal(Failure.NotFound, (await service.ReverseAsync(key, income.Id, new("Revocat"), default)).Error);
    }

    [PostgresFact]
    public async Task OtherIncomeHttpRequiresCsrfAdministrationAndNoStore()
    {
        const string password = "Fictional-batch!123";
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SeedAsync(fixture);
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString));
        await CreateUsersAsync(factory, scope, password);
        await using var db = fixture.Context();
        var bank = await db.BankAccounts.SingleAsync(b => b.CommunityId == scope.Community && b.Name == "Cobrament");
        var key = await CollectionFixtures.ImportAsync(db, bank, "50.00");
        using var admin = await LoginAsync(factory, "batch-admin@example.test", password);
        using var member = await LoginAsync(factory, "batch-resident@example.test", password);
        var path = $"/api/communities/{scope.Community}/statements/{key.Batch}/rows/{key.Row}/other-incomes";
        var response = await admin.GetAsync(path);
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl!.NoStore);
        var input = new OtherIncomeInput(Guid.NewGuid(), 0, "50.00", "50.00", "Prova HTTP", true);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(path, input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await member.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(member, path, input)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, path, input with { Confirmed = false })).StatusCode);
        (await SendAsync(admin, path, input)).EnsureSuccessStatusCode();
        (await SendAsync(admin, path, input)).EnsureSuccessStatusCode();
        var reversal = path + $"/{input.RequestId}/reversals";
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(reversal, new { reason = "Error" })).StatusCode);
        (await SendAsync(admin, reversal, new { reason = "Error" })).EnsureSuccessStatusCode();
        Assert.Equal("50.00", (await admin.GetFromJsonAsync<OtherIncomeReview>(path))!.Available);
    }
}
