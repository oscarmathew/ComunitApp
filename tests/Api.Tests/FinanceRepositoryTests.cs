using System.Text;
using ComunitApp.Application.Banking;
using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Finance;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Banking;
using ComunitApp.Infrastructure.Finance;
using ComunitApp.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;
namespace ComunitApp.Api.Tests;

public sealed class FinanceRepositoryTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private sealed record Setup(Guid Community, Guid Other, Guid User, Guid Member, Guid Category, Guid ForeignCategory, Guid Account);
    private static async Task<Setup> Seed(CommunityDbContext db)
    {
        var s = new Setup(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        db.Users.AddRange(new ApplicationUser { Id = s.User, UserName = "admin" }, new ApplicationUser { Id = s.Member, UserName = "member" }); db.Communities.AddRange(new Community(s.Community, "A", "UTC"), new Community(s.Other, "B", "UTC"));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, s.Community, s.User, true), MembershipFixtures.Create(db, s.Other, s.User, true), MembershipFixtures.Create(db, s.Community, s.Member));
        db.ExpenseCategories.AddRange(new ExpenseCategory(s.Community, s.Category, "Aigua", null), new ExpenseCategory(s.Other, s.ForeignCategory, "Other", null)); await db.SaveChangesAsync();
        Assert.Equal(FinancialWriteStatus.Written, (await new BankAccountRepository(db).CreateAsync(new(s.Community, s.Account, "Compte de proves", s.User, Now), default)).Status); return s;
    }
    private static StatementImportService Service(CommunityDbContext db, Setup s)
    {
        var access = new Access(s.Community); var current = new Current(s.User);
        return new(new StatementRepository(db), new BankAccountRepository(db), new CsvBankStatementParser(), access, current, new Clock(), new XlsxBankStatementParser());
    }
    private static MemoryStream Csv(string body) => new(Encoding.UTF8.GetBytes("Date;Description;Amount;Reference;Currency\n" + body));
    private static StatementMapping Mapping => new(';', "yyyy-MM-dd", '.', 0, 1, 2, ReferenceColumn: 3, CurrencyColumn: 4);
    [PostgresFact]
    public async Task UploadOnlyStagesAndReviewDistinguishesDuplicatesExistingExpensesAndIncome()
    {
        await using var fixture = await ContractDatabase.CreateAsync(); await using var db = fixture.Context(); var s = await Seed(db); var service = Service(db, s); var expenses = new ExpenseRepository(db);
        var manual = new Expense(s.Community, Guid.NewGuid(), s.Category, new(2026, 12, 8), "Aigua", "12.30", s.User, Now, "Manual");
        Assert.Equal(FinancialWriteStatus.Written, (await expenses.CreateAsync(manual, default)).Status);
        const string body = "2026-12-08;Aigua;-12.30;R1;EUR\n2026-12-08;Electricitat;-20;R2;EUR\n2026-12-08;Electricitat;-20;R2;EUR\n2026-12-08;Ingres;15;R3;EUR\n2026-12-08;Wrong currency;-10;R4;USD\n2026-12-08;Precision;-1.001;R5;EUR\n";
        var uploaded = (await service.UploadAsync(s.Community, s.Account, Csv(body), Mapping, default)).Value!;
        var again = (await service.UploadAsync(s.Community, s.Account, Csv(body), Mapping, default)).Value!; Assert.True(again.Existing); Assert.Equal(uploaded.BatchId, again.BatchId);
        Assert.Equal(1, await db.Expenses.CountAsync()); Assert.Equal(6, await db.StatementRows.CountAsync());
        var rows = (await service.RowsAsync(s.Community, uploaded.BatchId, new(), default)).Value!.Items; Assert.Equal(6, rows.Count); Assert.True(rows[0].PossibleMatch);
        var first = (await service.RowAsync(s.Community, uploaded.BatchId, rows[0].Id, default)).Value!; Assert.Equal(manual.Id, Assert.Single(first.Candidates).Id);
        Assert.Null((await service.ReviewAsync(s.Community, uploaded.BatchId, first.Id, new(1, "Link", null, manual.Id, false, null), default)).Error); Assert.Equal(1, await db.Expenses.CountAsync());
        Assert.Equal(Failure.Conflict, (await service.ReviewAsync(s.Community, uploaded.BatchId, rows[1].Id, new(1, "Create", s.Category, null, false, null), default)).Error);
        Assert.Null((await service.ReviewAsync(s.Community, uploaded.BatchId, rows[1].Id, new(1, "Create", s.Category, null, true, null), default)).Error);
        Assert.Null((await service.ReviewAsync(s.Community, uploaded.BatchId, rows[1].Id, new(1, "Create", s.Category, null, true, null), default)).Error); Assert.Equal(2, await db.Expenses.CountAsync());
        Assert.Equal(Failure.Conflict, (await service.ReviewAsync(s.Community, uploaded.BatchId, rows[2].Id, new(1, "Create", s.Category, null, false, null), default)).Error);
        Assert.Null((await service.ReviewAsync(s.Community, uploaded.BatchId, rows[2].Id, new(1, "Create", s.Category, null, true, "Separate legitimate charge"), default)).Error); Assert.Equal(3, await db.Expenses.CountAsync());
        for (var i = 3; i < rows.Count; i++) Assert.Equal(Failure.Conflict, (await service.ReviewAsync(s.Community, uploaded.BatchId, rows[i].Id, new(1, "Create", s.Category, null, true, null), default)).Error);
        Assert.Contains("statement.currency.invalid", rows[4].Errors); Assert.Contains("statement.amount.invalid", rows[5].Errors);
        Assert.Null((await service.ReviewAsync(s.Community, uploaded.BatchId, rows[4].Id, new(1, "Ignore", null, null, false, "Not EUR"), default)).Error);
        Assert.Null(await new StatementRepository(db).GetAsync(s.Community, uploaded.BatchId, s.Member, default));
        Assert.Empty(await new StatementRepository(db).RowsAsync(s.Other, uploaded.BatchId, s.User, new(), default));
        Assert.Empty(await new ExpenseRepository(db).ListAsync(s.Community, s.Member, new(), default));
    }
    [PostgresFact]
    public async Task ExpenseAndAccountWritesAreScopedIdempotentAndKeepLegitimateEqualCharges()
    {
        await using var fixture = await ContractDatabase.CreateAsync(); await using var db = fixture.Context(); var s = await Seed(db); var repo = new ExpenseRepository(db); var accounts = new BankAccountRepository(db);
        Assert.Equal(FinancialWriteStatus.DuplicateName, (await accounts.CreateAsync(new(s.Community, Guid.NewGuid(), " compte de proves ", s.User, Now), default)).Status);
        Assert.Equal(FinancialWriteStatus.NotFound, (await accounts.CreateAsync(new(s.Community, Guid.NewGuid(), "Forbidden", s.Member, Now), default)).Status);
        var e = new Expense(s.Community, Guid.NewGuid(), s.Category, new(2026, 12, 8), "Test", "1.20", s.User, Now, "Manual"); Assert.Equal(FinancialWriteStatus.Written, (await repo.CreateAsync(e, default)).Status); Assert.Equal(FinancialWriteStatus.Existing, (await repo.CreateAsync(e, default)).Status);
        Assert.Equal(FinancialWriteStatus.Conflict, (await repo.CreateAsync(new(s.Community, e.Id, s.Category, e.Date, "Different", "1.20", s.User, Now, "Manual"), default)).Status);
        Assert.Equal(FinancialWriteStatus.NotFound, (await repo.CreateAsync(new(s.Community, Guid.NewGuid(), s.ForeignCategory, e.Date, "Test", "1.20", s.User, Now, "Manual"), default)).Status);
        Assert.Equal(FinancialWriteStatus.Written, (await repo.CreateAsync(new(s.Community, Guid.NewGuid(), s.Category, e.Date, "Test", "1.20", s.User, Now, "Manual"), default)).Status); Assert.Equal(2, await db.Expenses.CountAsync());
        await Assert.ThrowsAsync<PostgresException>(() => db.GetService<IMigrator>().MigrateAsync("20261207181426_ExpenseCategories")); Assert.Equal(2, await db.Expenses.CountAsync());
    }
    [PostgresFact]
    public async Task ConcurrentConfirmationsCreateOnceAndFailureAfterInsertRollsBackExpense()
    {
        await using var fixture = await ContractDatabase.CreateAsync(); Setup s; Guid batch, row;
        await using (var db = fixture.Context()) { s = await Seed(db); var upload = (await Service(db, s).UploadAsync(s.Community, s.Account, Csv("2026-12-08;Test;-8.90;R;EUR\n"), Mapping, default)).Value!; batch = upload.BatchId; row = (await db.StatementRows.SingleAsync()).Id; }
        async Task<FinancialWrite<RowReview>> Confirm() { await using var db = fixture.Context(); return await new StatementRepository(db).ReviewAsync(s.Community, batch, row, s.User, new(1, "Create", s.Category, null, false, null), Now.AddSeconds(1), default); }
        var results = await Task.WhenAll(Confirm(), Confirm()); Assert.Single(results, r => r.Status == FinancialWriteStatus.Written); Assert.Single(results, r => r.Status == FinancialWriteStatus.Existing);
        await using (var db = fixture.Context())
        {
            Assert.Equal(1, await db.Expenses.CountAsync()); var upload = (await Service(db, s).UploadAsync(s.Community, s.Account, Csv("2026-12-08;Other;-9.90;R9;EUR\n"), Mapping, default)).Value!; var pending = await db.StatementRows.SingleAsync(r => r.BatchId == upload.BatchId);
            await db.Database.ExecuteSqlRawAsync("CREATE FUNCTION reject_review() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'test review failure'; END; $$; CREATE TRIGGER reject_review BEFORE UPDATE ON \"StatementRows\" FOR EACH ROW EXECUTE FUNCTION reject_review();");
            await Assert.ThrowsAsync<PostgresException>(() => new StatementRepository(db).ReviewAsync(s.Community, upload.BatchId, pending.Id, s.User, new(1, "Create", s.Category, null, false, null), Now.AddSeconds(1), default));
            Assert.Equal(1, await db.Expenses.CountAsync()); Assert.Equal("Pending", await db.StatementRows.Where(r => r.Id == pending.Id).Select(r => r.Status).SingleAsync());
        }
    }
    private sealed class Access(Guid community) : ICommunityAccessPolicy { public Task<bool> CanReadAsync(Guid id, CancellationToken ct) => Task.FromResult(id == community); public Task<bool> CanAdministerAsync(Guid id, CancellationToken ct) => Task.FromResult(id == community); }
    private sealed class Current(Guid user) : ICurrentAccount { public Guid? UserId => user; public bool IsAuthenticated => true; public Task<Account?> GetAsync(CancellationToken ct) => Task.FromResult<Account?>(null); }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
}
