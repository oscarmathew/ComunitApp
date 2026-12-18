using ComunitApp.Infrastructure.Services;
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
    public async Task SupplierCreditsRespectBothLimitsAndSeparatePriorYearsWithoutChangingTheClosedLedger()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var s = await Seed(db);
        var budgets = new BudgetRepository(db);
        var years = new YearEndService(new Current(s.User), new YearEndRepository(db, new TreasuryClock()));
        DateOnly first = new(2023, 4, 1), second = first.AddYears(1);
        foreach (var start in new[] { first, second })
        {
            await budgets.SaveAsync(s.Community, start, new(start.AddYears(1).AddDays(-1), 0, null,
                [new(s.Category, "400.00")]), s.User, default);
            await budgets.ApproveAsync(s.Community, start, new(1, start, start, "Acta", null), s.User, default);
        }
        var expenses = new ExpenseRepository(db);
        var expense = Guid.NewGuid();
        await expenses.CreateAsync(new(s.Community, expense, s.Category, new(2024, 1, 10),
            "Aigua", "300.00", s.User, Now, "Manual"), default);
        var import = Service(db, s);
        var batch = (await import.UploadAsync(s.Community, s.Account,
            Csv("2024-01-10;Factura;-300.00;A;EUR\n2024-02-01;Abonament;40.00;B;EUR\n2024-04-01;Ajust;260.00;C;EUR\n"),
            Mapping, default)).Value!.BatchId;
        var rows = (await import.RowsAsync(s.Community, batch, new(), default)).Value!.Items;
        var debit = new DebitKey(s.Community, batch, rows[0].Id);
        var credit = new StatementCredit(s.Community, batch, rows[1].Id);
        var later = credit with { Row = rows[2].Id };
        var service = new SupplierCreditService(new Current(s.User), new SupplierCreditRepository(db));
        async Task<SupplierCreditReview> Read(StatementCredit key) => (await service.ReviewAsync(key, new(), default)).Value!;
        Assert.Empty((await Read(credit)).Options.Items);
        var payments = new ExpensePaymentRepository(db);
        Assert.Null((await payments.PayAsync(debit, s.User, new(Guid.NewGuid(), 0, [new(expense,"300.00","300.00")],false), default)).Error);
        var target = Assert.Single((await Read(credit)).Options.Items);
        Assert.False(target.PriorYear);
        Assert.Equal("300.00", target.Available);
        var input = new SupplierCreditInput(Guid.NewGuid(), 0, expense, "40.00", "300.00", false, "Rectificació");
        Task<Outcome<Guid>> Save(SupplierCreditInput command) => service.RecordAsync(credit, command, default);
        Assert.Equal(Failure.Invalid, (await Save(input with { Amount = "40.001" })).Error);
        Assert.Equal(Failure.Invalid, (await Save(input with { Reason = "" })).Error);
        Assert.Equal(Failure.Conflict, (await Save(input with { Amount = "40.01" })).Error);
        Assert.Equal(Failure.Conflict, (await Save(input with { Expense = Guid.NewGuid() })).Error);
        Assert.Equal(Failure.NotFound, (await service.RecordAsync(credit with { Community = s.Other }, input, default)).Error);
        Assert.Equal(Failure.NotFound, (await new SupplierCreditRepository(db).RecordAsync(credit, s.Member, input, default)).Error);
        Assert.Equal(input.RequestId, (await Save(input)).Value);
        Assert.Equal(input.RequestId, (await Save(input)).Value);
        Assert.Equal(Failure.Conflict, (await Save(input with { Amount = "30" })).Error);
        var allocations = (await new CollectionRepository(db).CandidatesAsync(credit, s.User, new(), default)).Value!;
        Assert.Equal("0.00", allocations.Available);
        Assert.Equal(1, allocations.Revision);
        var payment = Assert.Single((await payments.ReadAsync(debit, s.User, new(), default)).Value!.History);
        Assert.Equal(Failure.Conflict, (await payments.ReverseAsync(debit, s.User, payment.Id, "Desfer", default)).Error);
        var reports = new ExpenseReportReader(db);
        var same = (await reports.ReadAsync(s.Community, s.User, new(first, second.AddDays(-1)), default))!;
        Assert.Equal("260.00", same.Total);
        Assert.Equal("260.00", Assert.Single(same.Categories).Total);
        Assert.Equal(expense, Assert.Single(same.Rows.Items, e => e.Amount == "-40.00").OriginalExpense);
        var snapshot = (await years.ReviewAsync(s.Community, first, default)).Value!;
        Assert.Equal("260.00", snapshot.Totals.Expenses);
        Assert.Equal("0.00", snapshot.Totals.Payable);
        Assert.Null((await years.CloseAsync(s.Community, first, new(Guid.NewGuid(), snapshot.Fingerprint, "Acta", true), default)).Error);
        var rejection = await Assert.ThrowsAsync<PostgresException>(() =>
            service.ReverseAsync(credit, input.RequestId, new("Error"), default));
        Assert.Equal("P4701", rejection.SqlState);
        var prior = Assert.Single((await Read(later)).Options.Items);
        Assert.True(prior.PriorYear);
        Assert.Equal("260.00", prior.Available);
        var adjustment = new SupplierCreditInput(Guid.NewGuid(), 0, expense, "100.00", "260.00", true, "Abonament");
        Assert.Equal(Failure.Conflict, (await service.RecordAsync(later, adjustment with { PriorYear = false }, default)).Error);
        Assert.Null((await service.RecordAsync(later, adjustment, default)).Error);
        Assert.Equal("160.00", (await Read(later)).Available);
        var last = adjustment with { RequestId = Guid.NewGuid(), Revision = 1, Amount = "160.00", Available = "160.00" };
        Assert.Null((await service.RecordAsync(later, last, default)).Error);
        Assert.Empty((await Read(later)).Options.Items);
        var report = (await reports.ReadAsync(s.Community, s.User, new(second, second.AddYears(1).AddDays(-1)), default))!;
        Assert.Equal("-260.00", report.Total);
        Assert.Equal("-260.00", report.PriorAdjustments);
        Assert.Empty(report.Categories);
        Assert.Equal("260.00", (await years.ReviewAsync(s.Community, first, default)).Value!.Totals.Expenses);
        Assert.Equal("-260.00", (await years.ReviewAsync(s.Community, second, default)).Value!.Totals.PriorAdjustments);
        Assert.Null((await service.ReverseAsync(later, last.RequestId, new("Error"), default)).Error);
        Assert.Null((await service.ReverseAsync(later, last.RequestId, new("Error"), default)).Error);
        Assert.Equal("160.00", (await Read(later)).Available);
        Assert.Equal(2, (await Read(later)).History.Count);
        var entries = (await expenses.GetAsync(s.Community, expense, s.User, default))!.SupplierCredits!;
        Assert.Equal(3, entries.Count);
        Assert.Equal("Error", Assert.Single(entries, item => item.Id == last.RequestId).Reversal);
        var treasury = new TreasuryRepository(db, new TreasuryClock());
        var summary = Assert.Single((await treasury.ListAsync(s.Community, s.User, new(), default)).Value!.Items);
        Assert.Equal("-160.00", summary.Net);
        Assert.Equal(1, summary.Pending);
        var csv = await reports.ReadExportAsync(s.Community, s.User, new(), 20, default);
        Assert.Contains("Ajust d’exercicis anteriors", Encoding.UTF8.GetString(new ExpenseCsvWriter().Write(csv!)));
        var blocked = await new StatementRepository(db).ReviewAsync(s.Community, later.Batch, later.Row, s.User,
            new(1, "Ignore", null, null, false, "Error"), Now, default);
        Assert.Equal(FinancialWriteStatus.Conflict, blocked.Status);
    }

    [PostgresFact]
    public async Task ClosingRequiresReconciliationAndPreservesOpenInvoicesAcrossLaterPayments()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var s = await Seed(db);
        DateOnly start = new(2025, 1, 1), end = new(2025, 12, 31);
        var budgets = new BudgetRepository(db);
        var service = new YearEndService(new Current(s.User), new YearEndRepository(db, new TreasuryClock()));
        async Task<YearEndReview> Review() => (await service.ReviewAsync(s.Community, start, default)).Value!;
        Task<Outcome<YearEndReview>> Close(CloseYear input) => service.CloseAsync(s.Community, start, input, default);
        await budgets.SaveAsync(s.Community, start, new(end, 0, null, [new(s.Category, "100.00")]), s.User, default);
        Assert.False((await Review()).CanClose);
        await budgets.ApproveAsync(s.Community, start, new(1, start, start, "Acta", null), s.User, default);
        var before = await Review();
        var input = new CloseYear(Guid.NewGuid(), before.Fingerprint, "Acta 2026", true);
        Assert.Equal(Failure.Invalid, (await Close(input with { Agreement = " " })).Error);
        Assert.Equal(Failure.Invalid, (await Close(input with { CoverageConfirmed = false })).Error);
        var member = new YearEndService(new Current(s.Member), new YearEndRepository(db, new TreasuryClock()));
        Assert.Equal(Failure.NotFound, (await member.CloseAsync(s.Community, start, input, default)).Error);
        var expenses = new ExpenseRepository(db);
        var id = Guid.NewGuid();
        await expenses.CreateAsync(new(s.Community, id, s.Category, end, "Aigua", "20.00", s.User, Now, "Manual"), default);
        Assert.Equal(Failure.Conflict, (await Close(input)).Error);
        var import = Service(db, s);
        var batch = (await import.UploadAsync(s.Community, s.Account,
            Csv("2025-12-31;Desembre;-10.00;A;EUR\n2026-01-01;Gener;-10.00;B;EUR\n"), Mapping, default)).Value!.BatchId;
        var rows = (await import.RowsAsync(s.Community, batch, new(), default)).Value!.Items;
        var payments = new ExpensePaymentRepository(db);
        var december = new DebitKey(s.Community, batch, rows[0].Id);
        var january = new DebitKey(s.Community, batch, rows[1].Id);
        var pending = await Review();
        Assert.False(pending.CanClose);
        Assert.Equal(Failure.Conflict, (await Close(input with { Fingerprint = pending.Fingerprint })).Error);
        Assert.Null((await payments.PayAsync(december, s.User,
            new(Guid.NewGuid(), 0, [new(id, "5.00", "20.00")], false), default)).Error);
        var partial = await Review();
        Assert.Equal(1, Assert.Single(partial.Accounts).Pending);
        Assert.Equal(Failure.Conflict, (await Close(input with { Fingerprint = partial.Fingerprint })).Error);
        Assert.Null((await payments.PayAsync(december, s.User,
            new(Guid.NewGuid(), 1, [new(id, "5.00", "15.00")], false), default)).Error);
        var ready = await Review();
        Assert.True(ready.CanClose);
        Assert.Equal("10.00", ready.Totals.Payable);
        input = input with { Fingerprint = ready.Fingerprint };
        async Task<Outcome<YearEndReview>> ConcurrentClose()
        {
            await using var connection = fixture.Context();
            return await new YearEndService(new Current(s.User), new YearEndRepository(connection, new TreasuryClock()))
                .CloseAsync(s.Community, start, input, default);
        }
        var attempts = await Task.WhenAll(ConcurrentClose(), ConcurrentClose());
        Assert.All(attempts, attempt => Assert.Null(attempt.Error));
        var closed = attempts[0].Value!;
        Assert.Equal(closed.Closure, attempts[1].Value!.Closure);
        Assert.False(closed.CanClose);
        Assert.Equal(s.User, closed.Closure!.Actor);
        Assert.Equal(closed.Closure, (await Close(input)).Value!.Closure);
        Assert.Equal(Failure.Conflict, (await Close(input with { RequestId = Guid.NewGuid() })).Error);
        Assert.Equal(Failure.Conflict, (await Close(input with { Agreement = "Different" })).Error);
        Assert.Null((await payments.PayAsync(january, s.User,
            new(Guid.NewGuid(), 0, [new(id, "10.00", "10.00")], false), default)).Error);
        Assert.Equal("10.00", (await Review()).Totals.Payable);
        Assert.Equal("0.00", Assert.Single(await expenses.ListAsync(s.Community, s.User, new(), default)).Remaining);
        var blocked = await Assert.ThrowsAsync<PostgresException>(() => expenses.CreateAsync(
            new(s.Community, Guid.NewGuid(), s.Category, end, "Tard", "1.00", s.User, Now, "Manual"), default));
        Assert.Equal("P4701", blocked.SqlState);
        var reversal = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO expense_payment_reversals(community,payment,actor,reason)
            SELECT community,id,actor,'Mistake' FROM expense_payments WHERE community={s.Community} AND debit={december.Row}
            """));
        Assert.Equal("P4701", reversal.SqlState);
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM financial_year_closures"));
        Assert.Equal(closed.Closure, (await Review()).Closure);
    }

    private sealed record ClosedLedger(DateOnly Start, string SavedExpenses, string DetailExpenses, string SavedPayable,
        string DetailPayable, string SavedIssued, string DetailIssued, string SavedReceivable, string DetailReceivable,
        string? SavedPrior, string DetailPrior, string? ExpenseList, string? MovementList, int Movements, int Resolved,
        string? Names);

    // Export groundwork (P1.2): proves which closed-year facts survive later events in PostgreSQL.
    [PostgresFact]
    public async Task ClosedYearLedgersKeepTheirDetailAndResolveMovementsAfterLaterEvents()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var s = await Seed(db);
        DateOnly empty = new(2023, 1, 1), previous = new(2024, 1, 1), year = new(2025, 1, 1);
        var budgets = new BudgetRepository(db);
        foreach (var (community, start) in new[] { (s.Community, empty), (s.Community, previous), (s.Community, year), (s.Other, empty) })
        {
            await budgets.SaveAsync(community, start, new(start.AddYears(1).AddDays(-1), 0, null,
                [new(community == s.Community ? s.Category : s.ForeignCategory, "100.00")]), s.User, default);
            await budgets.ApproveAsync(community, start, new(1, start, start, "Acta", null), s.User, default);
        }
        var service = new YearEndService(new Current(s.User), new YearEndRepository(db, new TreasuryClock()));
        async Task<YearEndReview> Close(DateOnly start)
        {
            var review = (await service.ReviewAsync(s.Community, start, default)).Value!;
            Assert.True(review.CanClose);
            return (await service.CloseAsync(s.Community, start, new(Guid.NewGuid(), review.Fingerprint, "Acta", true), default)).Value!;
        }
        var expenses = new ExpenseRepository(db);
        Guid old = Guid.NewGuid(), current = Guid.NewGuid();
        await expenses.CreateAsync(new(s.Community, old, s.Category, new(2024, 12, 1), "Aigua", "30.00", s.User, Now, "Manual"), default);
        await expenses.CreateAsync(new(s.Community, current, s.Category, new(2025, 12, 31), "=SUM(A1)", "20.00", s.User, Now, "Manual"), default);
        var import = Service(db, s);
        var batch = (await import.UploadAsync(s.Community, s.Account, Csv(
            "2024-12-20;Factura;-30.00;A;EUR\n2025-03-01;Abonament;5.00;B;EUR\n2025-12-31;Desembre;-10.00;C;EUR\n2026-01-15;Gener;-10.00;D;EUR\n"),
            Mapping, default)).Value!.BatchId;
        var rows = (await import.RowsAsync(s.Community, batch, new(), default)).Value!.Items;
        var payments = new ExpensePaymentRepository(db);
        Assert.Null((await payments.PayAsync(new(s.Community, batch, rows[0].Id), s.User,
            new(Guid.NewGuid(), 0, [new(old, "30.00", "30.00")], false), default)).Error);
        Assert.Equal("0.00", (await Close(empty)).Totals.Expenses);
        await Close(previous);
        var credits = new SupplierCreditService(new Current(s.User), new SupplierCreditRepository(db));
        Assert.Null((await credits.RecordAsync(new(s.Community, batch, rows[1].Id),
            new(Guid.NewGuid(), 0, old, "5.00", "30.00", true, "Abonament"), default)).Error);
        Assert.Null((await payments.PayAsync(new(s.Community, batch, rows[2].Id), s.User,
            new(Guid.NewGuid(), 0, [new(current, "10.00", "20.00")], false), default)).Error);
        var exporter = new YearEndExportService(new Current(s.User), new YearEndRepository(db, new TreasuryClock()), new YearEndExportWriter());
        async Task<(string Name, byte[] Bytes, Dictionary<string, List<string[]>> Files)> Export(Guid community, DateOnly start)
        {
            var file = (await exporter.ExportAsync(community, start, default)).Value!;
            return (file.FileName, file.Content, CsvZip.Read(file.Content));
        }
        static string Field(Dictionary<string, List<string[]>> files, string name) => files["resum.csv"].Single(r => r[0] == name)[1];
        static decimal Sum(List<string[]> rows, int column) =>
            rows.Skip(1).Sum(r => decimal.Parse(r[column].Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture));
        string[] frozen = ["resum.csv", "altres-ingressos.csv", "comptes.csv", "despeses.csv", "rebuts.csv", "moviments.csv"];
        var provisional = await Export(s.Community, year);
        var closed = await Close(year);
        Assert.Equal("15.00", closed.Totals.Expenses);
        Assert.Equal("-5.00", closed.Totals.PriorAdjustments);
        Assert.Equal("10.00", closed.Totals.Payable);

        // Export (P1.2): the detail adds up to the saved review and an open year is marked provisional.
        var atClosure = await Export(s.Community, year);
        Assert.Equal("comunitapp-exercici-2025-01-01-provisional.zip", provisional.Name);
        Assert.Equal("comunitapp-exercici-2025-01-01.zip", atClosure.Name);
        Assert.Equal(["altres-ingressos.csv", "comptes.csv", "despeses.csv", "moviments.csv", "rebuts.csv", "resum.csv", "traca.csv"], atClosure.Files.Keys.Order());
        Assert.StartsWith("Provisional", Field(provisional.Files, "Estat"));
        Assert.Equal("Tancat", Field(atClosure.Files, "Estat"));
        // Standard export: neither the closing agreement nor the closer's name.
        Assert.DoesNotContain(atClosure.Files.Values.SelectMany(f => f).SelectMany(r => r),
            cell => cell.Contains("Acta") || cell.Contains("Account fixture"));
        foreach (var name in frozen.Skip(1))
            Assert.Equal(CsvZip.Text(provisional.Files[name]), CsvZip.Text(atClosure.Files[name]));
        var expenseRows = atClosure.Files["despeses.csv"];
        Assert.Equal(("15,00", "10,00", "-5,00"), (Field(atClosure.Files, "Despeses (EUR)"),
            Field(atClosure.Files, "Pendent de pagar a la fi (EUR)"), Field(atClosure.Files, "Ajustos d’exercicis anteriors (EUR)")));
        Assert.Equal((15.00m, 10.00m), (Sum(expenseRows, 4), Sum(expenseRows, 5)));
        var adjustmentRow = expenseRows.Single(r => r[3] == "Ajust d’exercici anterior");
        Assert.Equal(["2025-03-01", "Aigua", "Ajust d’exercici anterior", "-5,00", "0,00"], adjustmentRow[1..]);
        // December invoice: 20 € with 10 € paid in December; its free-text description is not exported.
        Assert.Equal(["ID", "Data", "Categoria", "Origen", "Import (EUR)", "Pendent de pagar a la fi (EUR)"], expenseRows[0]);
        Assert.Equal([current.ToString(), "2025-12-31", "Aigua", "Manual", "20,00", "10,00"],
            expenseRows.Single(r => r[0] == current.ToString()));
        Assert.Equal(["Compte de proves"], atClosure.Files["moviments.csv"].Skip(1).Select(r => r[1]).Distinct());
        Assert.Equal(2, atClosure.Files["moviments.csv"].Count - 1);
        Assert.All(atClosure.Files["moviments.csv"].Skip(1), r => Assert.Equal(("Vàlid", ""), (r[6], r[7])));
        // Standard export: no bank concept or reference from the statement rows in any file.
        Assert.Equal(["ID", "Compte", "Fila", "Data", "Data valor", "Import (EUR)", "Estat", "Codis d’error"],
            atClosure.Files["moviments.csv"][0]);
        Assert.DoesNotContain(atClosure.Files.Values.SelectMany(f => f).SelectMany(r => r),
            cell => cell is "Desembre" or "Factura" or "C" or "Abonament" || cell.Contains("SUM(A1)"));
        var traceAtClosure = atClosure.Files["traca.csv"].Skip(1).ToList();
        Assert.Equal(["Abonament de proveïdor", "Pagament de despesa"], traceAtClosure.Select(r => r[2]));
        Assert.All(traceAtClosure, r => Assert.Equal(("Registre", "Dins l’exercici", "No"), (r[1], r[5], r[14])));
        Assert.Equal((current.ToString(), "10,00"), (traceAtClosure[1][7], traceAtClosure[1][12]));
        // The credit keeps its link to the 2024 invoice outside this ZIP and points to its own line in despeses.csv.
        Assert.Equal([old.ToString(), "No", adjustmentRow[0], "Sí"], traceAtClosure[0][7..11]);
        // Later events: a January payment of the December invoice and a category rename.
        Assert.Null((await payments.PayAsync(new(s.Community, batch, rows[3].Id), s.User,
            new(Guid.NewGuid(), 0, [new(current, "10.00", "10.00")], false), default)).Error);
        Assert.Equal(1, await db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE "ExpenseCategories" SET "Name"='Subministrament' WHERE "CommunityId"={s.Community} AND "Id"={s.Category}"""));

        // A re-export after later events keeps the historical files and only adds the later payment to the trace.
        var afterward = await Export(s.Community, year);
        Assert.Equal(afterward.Bytes, (await Export(s.Community, year)).Bytes);
        foreach (var name in frozen)
            Assert.Equal(CsvZip.Text(atClosure.Files[name]), CsvZip.Text(afterward.Files[name]));
        var laterTrace = afterward.Files["traca.csv"].Skip(1).ToList();
        Assert.Equal(CsvZip.Text(traceAtClosure), CsvZip.Text(laterTrace[..2]));
        Assert.Equal(["Pagament de despesa", "2026-01-15", "Posterior a l’exercici", "10,00", "Sí"],
            laterTrace[2].Where((_, i) => i is 2 or 4 or 5 or 12 or 14));
        var emptyExport = await Export(s.Community, empty);
        Assert.Equal(("0,00", "0,00"), (Field(emptyExport.Files, "Despeses (EUR)"), Field(emptyExport.Files, "Ajustos d’exercicis anteriors (EUR)")));
        Assert.All(new[] { "despeses.csv", "rebuts.csv", "moviments.csv", "traca.csv" }, name => Assert.Single(emptyExport.Files[name]));
        // A closure written before prior-year adjustments existed has no such total; it must stay absent.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO financial_year_closures(community,start_date,end_date,version,request_id,fingerprint,agreement,actor,review,ledger)
            SELECT {s.Other},start_date,end_date,version,{Guid.NewGuid()},fingerprint,agreement,actor,
                review #- {new[] { "Totals", "PriorAdjustments" }} #- {new[] { "Totals", "OtherIncome" }},
                ledger - 'otherIncomes'
            FROM financial_year_closures WHERE community={s.Community} AND start_date={empty}
            """);
        var legacy = (await service.ReviewAsync(s.Other, empty, default)).Value!;
        Assert.Null(legacy.Totals.PriorAdjustments);
        Assert.Null(legacy.Totals.OtherIncome);
        Assert.Equal("0.00", legacy.Totals.Expenses);
        // The old closure has no prior-year total: the export says so instead of printing zero.
        Assert.Equal("No disponible", Field((await Export(s.Other, empty)).Files, "Ajustos d’exercicis anteriors (EUR)"));
        Assert.Equal("No disponible", Field((await Export(s.Other, empty)).Files, "Altres ingressos (EUR)"));
        var member = new YearEndService(new Current(s.Member), new YearEndRepository(db, new TreasuryClock()));
        Assert.Equal(Failure.NotFound, (await member.ReviewAsync(s.Community, year, default)).Error);
        Assert.Equal(Failure.NotFound, (await member.ReviewAsync(s.Other, empty, default)).Error);
        var memberExport = new YearEndExportService(new Current(s.Member), new YearEndRepository(db, new TreasuryClock()), new YearEndExportWriter());
        Assert.Equal(Failure.NotFound, (await memberExport.ExportAsync(s.Community, year, default)).Error);
        Assert.Equal(Failure.NotFound, (await memberExport.ExportAsync(s.Other, empty, default)).Error);

        Task<List<ClosedLedger>> Ledgers(Guid community) => db.Database.SqlQuery<ClosedLedger>($"""
            SELECT c.start_date AS "Start",
                c.review->'Totals'->>'Expenses' AS "SavedExpenses",
                (SELECT (coalesce(sum((e->>'amount')::numeric),0)+0.00)::text FROM jsonb_array_elements(coalesce(nullif(c.ledger->'expenses','null'),'[]')) e) AS "DetailExpenses",
                c.review->'Totals'->>'Payable' AS "SavedPayable",
                (SELECT (coalesce(sum((e->>'remaining')::numeric),0)+0.00)::text FROM jsonb_array_elements(coalesce(nullif(c.ledger->'expenses','null'),'[]')) e) AS "DetailPayable",
                c.review->'Totals'->>'Issued' AS "SavedIssued",
                (SELECT (coalesce(sum((r->>'amount')::numeric),0)+0.00)::text FROM jsonb_array_elements(coalesce(nullif(c.ledger->'receipts','null'),'[]')) r) AS "DetailIssued",
                c.review->'Totals'->>'Receivable' AS "SavedReceivable",
                (SELECT (coalesce(sum((r->>'remaining')::numeric),0)+0.00)::text FROM jsonb_array_elements(coalesce(nullif(c.ledger->'receipts','null'),'[]')) r) AS "DetailReceivable",
                c.review->'Totals'->>'PriorAdjustments' AS "SavedPrior",
                (SELECT (coalesce(sum((e->>'amount')::numeric),0)+0.00)::text FROM jsonb_array_elements(coalesce(nullif(c.ledger->'expenses','null'),'[]')) e
                    WHERE e->>'origin'='PriorAdjustment') AS "DetailPrior",
                jsonb_typeof(c.ledger->'expenses') AS "ExpenseList", jsonb_typeof(c.ledger->'movements') AS "MovementList",
                (SELECT count(*) FROM jsonb_array_elements_text(coalesce(nullif(c.ledger->'movements','null'),'[]')))::int AS "Movements",
                (SELECT count(*) FROM jsonb_array_elements_text(coalesce(nullif(c.ledger->'movements','null'),'[]')) m
                    JOIN "StatementRows" r ON r."CommunityId"=c.community AND r."Id"=m::uuid
                    AND r."Date" BETWEEN c.start_date AND c.end_date)::int AS "Resolved",
                (SELECT string_agg(DISTINCT e->>'name',',') FROM jsonb_array_elements(coalesce(nullif(c.ledger->'expenses','null'),'[]')) e) AS "Names"
            FROM financial_year_closures c WHERE c.community={community} ORDER BY c.start_date
            """).ToListAsync();
        var ledgers = await Ledgers(s.Community);
        Assert.Equal(new[] { empty, previous, year }, ledgers.Select(l => l.Start));
        Assert.All(ledgers, l =>
        {
            Assert.Equal(l.SavedExpenses, l.DetailExpenses);
            Assert.Equal(l.SavedPayable, l.DetailPayable);
            Assert.Equal(l.SavedIssued, l.DetailIssued);
            Assert.Equal(l.SavedReceivable, l.DetailReceivable);
            Assert.Equal(l.SavedPrior, l.DetailPrior);
            Assert.Equal(l.Movements, l.Resolved);
        });
        // Empty years store JSON null rather than empty arrays.
        Assert.Equal("null", ledgers[0].ExpenseList);
        Assert.Equal("null", ledgers[0].MovementList);
        Assert.Equal(0, ledgers[0].Movements);
        Assert.Equal(1, ledgers[1].Movements);
        Assert.Equal(2, ledgers[2].Movements);
        Assert.Equal("Aigua", ledgers[2].Names);
        Assert.Equal("10.00", ledgers[2].SavedPayable);
        var stored = Assert.Single(await Ledgers(s.Other));
        Assert.Null(stored.SavedPrior);
        Assert.Equal("0.00", stored.DetailPrior);

        // Payments remain linked to their bank rows, so events after year end can be told apart by date.
        var later = await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM active_expense_payments p
            JOIN "StatementRows" r ON r."CommunityId"=p.community AND r."Id"=p.debit
            WHERE p.community={s.Community} AND p.expense={current} AND r."Date">{year.AddYears(1).AddDays(-1)}
            """).SingleAsync();
        Assert.Equal(1, later);
        Assert.Equal("10.00", (await service.ReviewAsync(s.Community, year, default)).Value!.Totals.Payable);

        // Revoking administration closes the export immediately.
        await db.CommunityMemberships.Where(m => m.CommunityId == s.Community && m.UserId == s.User)
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.IsAdministrator, false));
        Assert.Equal(Failure.NotFound, (await exporter.ExportAsync(s.Community, year, default)).Error);
    }

    [PostgresFact]
    public async Task YearEndReviewUsesFiscalBoundariesAndTheExactHistoricalBalanceWithoutClosingTheYear()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var s = await Seed(db);
        DateOnly start = new(2024, 4, 1), end = new(2025, 3, 31);
        var budgets = new BudgetRepository(db);
        var review = new YearEndService(new Current(s.User), new YearEndRepository(db, new Clock()));
        Assert.Equal(Failure.NotFound, (await review.ReviewAsync(s.Community, start, default)).Error);
        Assert.Equal(1, (await budgets.SaveAsync(s.Community, start,
            new(end, 0, null, [new(s.Category, "100.00")]), s.User, default)).Value);
        var draft = (await review.ReviewAsync(s.Community, start, default)).Value!;
        Assert.Null(draft.ApprovedVersion);
        Assert.Null(Assert.Single(draft.Accounts).ConfirmedBalance);
        Assert.Equal(2, (await budgets.ApproveAsync(s.Community, start,
            new(1, start, start, "Acta", null), s.User, default)).Value);
        var import = Service(db, s);
        var upload = await import.UploadAsync(s.Community, s.Account,
            Csv("2024-03-31;Before;1.00;A;EUR\n2024-04-01;First;2.00;B;EUR\n" +
                "2025-03-31;Last;-3.00;C;EUR\n2025-04-01;After;-4.00;D;EUR\n" +
                "2025-01-01;Invalid;NA;E;EUR\ninvalid;Undated;6.00;F;EUR\n"), Mapping, default);
        Assert.Null(upload.Error);
        var treasury = new TreasuryRepository(db, new Clock());
        Assert.Equal(1, (await treasury.ConfirmAsync(s.Community, s.Account, s.User, end, 100m, 0, default)).Value);
        Assert.Equal(2, (await treasury.ConfirmAsync(s.Community, s.Account, s.User, end, 0m, 1, default)).Value);
        Assert.Equal(3, (await treasury.ConfirmAsync(s.Community, s.Account, s.User, end.AddDays(1), 200m, 2, default)).Value);
        var result = (await review.ReviewAsync(s.Community, start, default)).Value!;
        Assert.Equal(end, result.End);
        Assert.Equal(2, result.ApprovedVersion);
        Assert.Equal(2, result.LatestVersion);
        var account = Assert.Single(result.Accounts);
        Assert.Equal("0.00", account.ConfirmedBalance);
        Assert.Equal(2, account.BalanceRevision);
        Assert.Equal(2, account.Movements);
        Assert.Equal(2, account.Pending);
        Assert.Equal(1, account.Errors);
        Assert.Equal(1, account.UndatedErrors);
        Assert.False(result.CanClose);
        Assert.Equal(Failure.Conflict, (await review.CloseAsync(s.Community, start,
            new(Guid.NewGuid(), result.Fingerprint, "Acta", true), default)).Error);
        var member = new YearEndService(new Current(s.Member), new YearEndRepository(db, new Clock()));
        Assert.Equal(Failure.NotFound, (await member.ReviewAsync(s.Community, start, default)).Error);
        Assert.Equal(Failure.NotFound, (await review.ReviewAsync(s.Other, start, default)).Error);
        Assert.Equal(Failure.NotFound, (await review.ReviewAsync(s.Community, start.AddDays(1), default)).Error);
    }

    [PostgresFact]
    public async Task StatementEvidenceSurvivesReviewAndRejectsUnrecordedDeletion()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var s = await Seed(db);
        var import = Service(db, s);
        var batch = (await import.UploadAsync(s.Community, s.Account,
            Csv("2026-12-01;Factura;-20.00;A;EUR\n"), Mapping, default)).Value!.BatchId;
        var row = Assert.Single((await import.RowsAsync(s.Community, batch, new(), default)).Value!.Items);

        async Task Reject(FormattableString command)
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(command));
            Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
            Assert.Contains("immutable", error.MessageText);
        }

        await Reject($"""UPDATE "StatementBatches" SET "CreatedAt"=now() WHERE "Id"={batch}""");
        await Reject($"""DELETE FROM "StatementRows" WHERE "Id"={row.Id}""");
        await Reject($"""UPDATE "StatementRows" SET "SignedAmount"='-10.00' WHERE "Id"={row.Id}""");
        await Reject($"""
            UPDATE "StatementRows" SET "Status"='Ignored',"Version"=2,"ReviewedAt"=now(),
                "ReviewedByUserId"={s.User},"Reference"=NULL WHERE "Id"={row.Id}
            """);
        var result = await import.ReviewAsync(s.Community, batch, row.Id,
            new(1, "Create", s.Category, null, false, null), default);
        Assert.NotNull(result.Value!.ExpenseId);
        await Reject($"""UPDATE "StatementRows" SET "ReviewedByUserId"={s.Member} WHERE "Id"={row.Id}""");
        await Reject($"""DELETE FROM "StatementRows" WHERE "Id"={row.Id}""");
        await Reject($"""DELETE FROM "StatementBatches" WHERE "Id"={batch}""");
        var saved = await db.StatementRows.AsNoTracking().SingleAsync(r => r.Id == row.Id);
        Assert.Equal(s.User, saved.ReviewedByUserId);
        Assert.Equal("A", saved.Reference);
        Assert.Equal(result.Value.ExpenseId, saved.ExpenseId);
    }

    [PostgresFact]
    public async Task ClassificationKeepsTheOriginalAndBankEvidenceAndRejectsStaleOrForeignChanges()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var s = await Seed(db);
        var category = Guid.NewGuid();
        db.ExpenseCategories.Add(new ExpenseCategory(s.Community, category, "Manteniment", null));
        await db.SaveChangesAsync();
        var import = Service(db, s);
        var batch = (await import.UploadAsync(s.Community, s.Account,
            Csv("2026-12-01;Factura;-20.00;A;EUR\n"), Mapping, default)).Value!.BatchId;
        var row = Assert.Single((await import.RowsAsync(s.Community, batch, new(), default)).Value!.Items);
        var created = await import.ReviewAsync(s.Community, batch, row.Id, new(1, "Create", s.Category, null, false, null), default);
        var expense = created.Value!.ExpenseId!.Value;
        var changes = new ExpenseCorrectionRepository(db);
        var service = new ExpenseCorrectionService(changes, new Access(s.Community), new Current(s.User), new Clock());
        Task<Outcome<Guid>> Save(ExpenseCorrectionInput input) => service.RecordAsync(s.Community, expense, input, default);
        var edit = new ExpenseCorrectionInput(Guid.NewGuid(), "Classify", " Error ", Classification: new(category, " Ascensor "));
        Assert.Equal(Failure.Invalid, (await Save(edit with { Reason = " " })).Error);
        Assert.Equal(Failure.Invalid, (await Save(edit with { Replacement = new(Guid.NewGuid(), category, new(2026,1,1), "X", "5") })).Error);
        Assert.Equal(Failure.Conflict, (await Save(edit with { Classification = new(s.ForeignCategory, "Altra") })).Error);
        Assert.Equal(Failure.Conflict, (await Save(edit with { Classification = new(s.Category, "Factura") })).Error);
        foreach (var (community, actor) in new[] { (s.Other, s.User), (s.Community, s.Member) })
            Assert.Equal(Failure.NotFound, (await changes.RecordAsync(community, expense, actor, edit.RequestId,
                "Error", null, default, 0, edit.Classification)).Error);
        Assert.Equal(expense, (await Save(edit)).Value);
        Assert.Equal(expense, (await Save(edit)).Value);
        Assert.Equal(Failure.Conflict, (await Save(edit with { Reason = "Canvi" })).Error);
        var next = edit with { RequestId = Guid.NewGuid(), Classification = new(category, "Ascensor 2") };
        Assert.Equal(Failure.Conflict, (await Save(next)).Error);
        Assert.Equal(expense, (await Save(next with { Revision = 1 })).Value);
        Assert.Equal(expense, (await Save(edit)).Value);
        var detail = (await new ExpenseRepository(db).GetAsync(s.Community, expense, s.User, default))!;
        Assert.True(detail.CanClassify);
        Assert.False(detail.CanCorrect);
        Assert.Equal(row.Id, Assert.Single(detail.StatementLinks!).Row);
        Assert.Equal("20.00", detail.Remaining);
        Assert.Equal("Ascensor 2", detail.Description);
        Assert.Equal("Ascensor", detail.Classifications![0].Description);
        Assert.Equal("Aigua", detail.Classifications[1].PreviousCategory);
        Assert.Equal(2, (await service.HistoryAsync(s.Community, 1, default)).Value!.Items.Count);
        Assert.Equal("Factura", (await db.Expenses.SingleAsync()).Description);
        var reports = new ExpenseReportReader(db);
        Assert.Equal("20.00", (await reports.ReadAsync(s.Community, s.User, new(CategoryId:category), default))!.Total);
        Assert.Equal(0, (await reports.ReadAsync(s.Community, s.User, new(CategoryId:s.Category), default))!.Count);
        Assert.Equal("Ascensor 2", Assert.Single((await reports.ReadExportAsync(s.Community,s.User,new(),10,default))!).Description);
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM expense_classifications WHERE community={s.Community}"));
    }

    [PostgresFact]
    public async Task StatementGroupValidatesAllRowsBeforeCommitAndReplaysOnlyTheSameSelection()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var s = await Seed(db);
        var import = Service(db, s);
        var repo = new StatementGroupRepository(db);
        var service = new StatementGroupService(repo, new Access(s.Community), new Current(s.User), new Clock());
        async Task Upload(string data) =>
            Assert.Null((await import.UploadAsync(s.Community, s.Account, Csv(data), Mapping, default)).Error);
        await Upload("2026-02-01;Supply;-10.50;X;EUR\n2026-02-01;Supply;20;Y;EUR\n2026-02-01;Other;-15;Z;EUR\n");
        await Upload("2026-03-01;Supply;-10.50;A;EUR\n2026-03-01;IMPAGADOS;-9;B;EUR\n2026-03-02;Supply;-17;C;EUR\n");
        var items = (await service.PendingAsync(s.Community, s.Account, 1, default)).Value!.Items;
        Assert.Equal(6, items.Count);
        Assert.Null(await repo.PendingAsync(s.Community, s.Account, s.Member, 1, default));
        Assert.Null(await repo.PendingAsync(s.Other, s.Account, s.User, 1, default));
        var first = items.First(r => r.Amount == "-10.5");
        var last = items.Last(r => r.Amount == "-10.5");
        Assert.NotEqual(first.BatchId, last.BatchId);
        GroupReviewInput Request(GroupCandidate second) => new(Guid.NewGuid(), s.Category,
            [new(first.Id, first.Version), new(second.Id, second.Version)]);
        var input = Request(last);
        Task<Outcome<int>> Submit(GroupReviewInput request) => service.CreateAsync(s.Community, s.Account, request, default);
        Assert.Equal(Failure.Invalid, (await Submit(Request(first))).Error);
        Assert.Equal(Failure.NotFound, (await repo.CreateAsync(s.Community, s.Account, s.Member, input, Now, default)).Error);
        Assert.Equal(Failure.NotFound, (await Submit(input with { CategoryId = s.ForeignCategory })).Error);
        foreach (var row in items.Where(r => !r.CanGroup || r.Description == "Other"))
            Assert.Equal(Failure.Conflict, (await Submit(Request(row))).Error);
        var stale = input.Rows.MaxBy(r => r.Id)!;
        Assert.Equal(Failure.Conflict, (await Submit(input with {
            Rows = input.Rows.Select(r => r == stale ? r with { Version = 99 } : r).ToArray() })).Error);
        Assert.Empty(await db.Expenses.ToListAsync());
        Assert.All(await db.StatementRows.ToListAsync(), r => Assert.Equal("Pending", r.Status));
        async Task<Outcome<int>> Concurrent(GroupReviewInput request)
        {
            await using var context = fixture.Context();
            return await new StatementGroupRepository(context).CreateAsync(s.Community, s.Account, s.User, request, Now, default);
        }
        var competing = Request(last);
        var attempts = await Task.WhenAll(Concurrent(input), Concurrent(competing));
        Assert.Single(attempts, a => a.Error == Failure.Conflict);
        var winner = attempts[0].Error is null ? input : competing;
        Assert.Equal(2, (await Submit(winner with { Rows = winner.Rows.Reverse().ToArray() })).Value);
        Assert.Equal(Failure.Conflict, (await Submit(winner with { Rows = [winner.Rows[0]] })).Error);
        Assert.Equal(21m, await db.Expenses.SumAsync(e => e.Amount));
        Assert.Equal(2, await db.StatementRows.CountAsync(r => r.Status == "Created" && r.ReviewedByUserId == s.User));
        Assert.Equal(4, (await service.PendingAsync(s.Community, s.Account, 1, default)).Value!.Items.Count);
        await Upload("2026-04-01;Supply;-10.50;D;EUR\n2026-04-02;Supply;-4;E;EUR\n2026-04-02;Supply;-4;E;EUR\n");
        var matches = (await service.PendingAsync(s.Community, s.Account, 1, default)).Value!.Items.Where(r => r.PossibleMatch).ToList();
        Assert.Equal(3, matches.Count);
        foreach (var match in matches)
            Assert.Equal(Failure.Conflict, (await Submit(new(Guid.NewGuid(), s.Category, [new(match.Id, match.Version)]))).Error);
    }

    [PostgresFact]
    public async Task CorrectionsPreserveHistoryAndOnlyCurrentExpensesAffectReportsAndDashboard()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var s = await Seed(db);
        var expenses = new ExpenseRepository(db);
        var repo = new ExpenseCorrectionRepository(db);
        var service = new ExpenseCorrectionService(repo, new Access(s.Community), new Current(s.User), new Clock());
        var original = new Expense(s.Community, Guid.NewGuid(), s.Category, new(2025, 12, 31), "Aigua", "10.00", s.User, Now, "Manual");
        await expenses.CreateAsync(original, default);
        var id = Guid.NewGuid();
        var data = new ExpenseInput(id, s.Category, new(2026, 1, 1), "Aigua", "15.25");
        var change = new ExpenseCorrectionInput(id, "Replace", "Factura revisada", data);
        Task<Outcome<Guid>> Change(ExpenseCorrectionInput input) => service.RecordAsync(s.Community, original.Id, input, default);
        Assert.True((await expenses.GetAsync(s.Community, original.Id, s.User, default))!.CanCorrect);
        Assert.Equal(Failure.Invalid, (await Change(change with { Reason = "  " })).Error);
        Assert.Equal(Failure.Invalid, (await Change(change with { Replacement = null })).Error);
        Assert.Equal(Failure.Invalid, (await Change(change with { Action = "Cancel" })).Error);
        Assert.Equal(Failure.Invalid, (await Change(change with { Replacement = data with { Amount = "1.555" } })).Error);
        Assert.Equal(Failure.Conflict, (await Change(change with { Replacement = data with { Date = original.Date, Amount = "10" } })).Error);
        Assert.Equal(Failure.NotFound, (await Change(change with { Replacement = data with { CategoryId = s.ForeignCategory } })).Error);
        Assert.Equal(Failure.NotFound, (await repo.RecordAsync(s.Other, original.Id, s.User, id, "Error", null, default)).Error);
        Assert.Equal(Failure.NotFound, (await repo.RecordAsync(s.Community, original.Id, s.Member, id, "Error", null, default)).Error);
        Assert.Equal(id, (await Change(change)).Value);
        Assert.Equal(id, (await Change(change)).Value);
        Assert.Equal(Failure.Conflict, (await Change(change with { Reason = "Altre" })).Error);
        Assert.Equal(FinancialWriteStatus.Existing, (await expenses.CreateAsync(original, default)).Status);
        var old = (await expenses.GetAsync(s.Community, original.Id, s.User, default))!;
        Assert.False(old.CanCorrect);
        Assert.Null(old.Remaining);
        Assert.Equal("10.00", old.Amount);
        Assert.Equal(id, old.Correction!.Replacement);
        Assert.Equal(s.User, old.Correction.Actor);
        Assert.Equal(old.Correction, (await expenses.GetAsync(s.Community, id, s.User, default))!.Previous);
        Assert.Equal(id, Assert.Single(await expenses.ListAsync(s.Community, s.User, new(), default)).Id);
        var reports = new ExpenseReportReader(db);
        Assert.Equal(0, (await reports.ReadAsync(s.Community, s.User, new(To: original.Date), default))!.Count);
        Assert.Equal("15.25", (await reports.ReadAsync(s.Community, s.User, new(From: data.Date), default))!.Total);
        Assert.Equal(id, Assert.Single((await reports.ReadExportAsync(s.Community, s.User, new(), 10, default))!).Id);
        var dashboard = new FinanceDashboardRepository(db, new TreasuryClock());
        var overview = (await dashboard.ReadAsync(s.Community, s.User, default))!;
        Assert.Equal("15.25", Assert.Single(overview.Spending).Amount);
        Assert.Equal("15.25", overview.Expenses.Amount);
        var cancel = new ExpenseCorrectionInput(Guid.NewGuid(), "Cancel", "Duplicada");
        Assert.Equal(Failure.Conflict, (await Change(cancel)).Error);
        async Task<Outcome<Guid>> Cancel(Guid request)
        {
            await using var context = fixture.Context();
            return await new ExpenseCorrectionRepository(context).RecordAsync(s.Community, id, s.User, request, cancel.Reason, null, default);
        }
        var attempts = await Task.WhenAll(Cancel(cancel.RequestId), Cancel(Guid.NewGuid()));
        Assert.Single(attempts, a => a.Error == Failure.Conflict);
        Assert.Single(attempts, a => a.Value == id);
        Assert.Empty(await expenses.ListAsync(s.Community, s.User, new(), default));
        Assert.Empty((await reports.ReadExportAsync(s.Community, s.User, new(), 10, default))!);
        Assert.Empty((await dashboard.ReadAsync(s.Community, s.User, default))!.Spending);
        Assert.Equal(0, (await dashboard.ReadAsync(s.Community, s.User, default))!.Expenses.Count);
        Assert.Equal(2, (await service.HistoryAsync(s.Community, 1, default)).Value!.Items.Count);
        Assert.Empty(await repo.HistoryAsync(s.Community, s.Member, new(), default));
        Assert.Equal(2, await db.Expenses.CountAsync());
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM expense_corrections WHERE community={s.Community}"));
    }

    [PostgresFact]
    public async Task ExpenseSettlementIsAtomicScopedAndReversible()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var s = await Seed(db);
        var service = Service(db, s);
        var expenses = new ExpenseRepository(db);
        var repo = new ExpensePaymentRepository(db);
        var treasury = new TreasuryRepository(db, new TreasuryClock());
        async Task<TreasuryAccount> Summary() =>
            Assert.Single((await treasury.ListAsync(s.Community, s.User, new(), default)).Value!.Items);
        Assert.Equal(Failure.NotFound, (await treasury.ListAsync(s.Community, s.Member, new(), default)).Error);
        Assert.Empty((await treasury.ListAsync(s.Other, s.User, new(), default)).Value!.Items);
        Assert.Null((await Summary()).ImportedAt);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        foreach (var id in new[] { first, second })
            await expenses.CreateAsync(new(s.Community, id, s.Category, new(2026, 12, 1),
                "Aigua", "10.00", s.User, Now, "Manual"), default);
        const string body = "2026-12-08;Agrupat;-15;R1;EUR\n2026-12-09;Final;-5;R2;EUR\n2026-12-10;Credit;5;R3;EUR\n";
        var batch = (await service.UploadAsync(s.Community, s.Account, Csv(body), Mapping, default)).Value!.BatchId;
        var rows = (await service.RowsAsync(s.Community, batch, new(), default)).Value!.Items;
        var key = new DebitKey(s.Community, batch, rows[0].Id);
        var input = new ExpensePaymentInput(Guid.NewGuid(), 0, [new(first, "10.00", "10.00"), new(second, "5.00", "10.00")], false);
        Assert.Equal(Failure.NotFound, (await repo.PayAsync(key, s.Member, input, default)).Error);
        Assert.Equal(Failure.NotFound, (await repo.PayAsync(key with { Community = s.Other }, s.User, input, default)).Error);
        Assert.Equal(Failure.NotFound, (await repo.PayAsync(key with { Row = rows[2].Id }, s.User, input, default)).Error);
        foreach (var bad in new[] { input.Lines[1] with { Amount = "5.01" }, input.Lines[1] with { Expense = Guid.NewGuid() },
            input.Lines[1] with { Remaining = "8.00" }, input.Lines[0] })
            Assert.Equal(Failure.Conflict, (await repo.PayAsync(key, s.User, input with { Lines = [input.Lines[0], bad] }, default)).Error);
        Assert.Empty((await repo.ReadAsync(key, s.User, new(), default)).Value!.History);
        async Task<Outcome<Guid>> Pay()
        {
            await using var context = fixture.Context();
            return await new ExpensePaymentRepository(context).PayAsync(key, s.User, input with { RequestId = Guid.NewGuid() }, default);
        }
        var attempts = await Task.WhenAll(Pay(), Pay());
        var winner = Assert.Single(attempts, a => a.Error is null);
        Assert.Single(attempts, a => a.Error == Failure.Conflict);
        Assert.Null((await repo.PayAsync(key, s.User, input with { RequestId = winner.Value }, default)).Error);
        foreach (var expenseId in new[] { first, second })
        {
            var detail = (await expenses.GetAsync(s.Community, expenseId, s.User, default))!;
            Assert.False(detail.CanCorrect);
            var proposed = new Expense(s.Community, Guid.NewGuid(), s.Category, detail.Date, detail.Description,
                "11.00", s.User, Now, "Manual");
            var blocked = await new ExpenseCorrectionRepository(db).RecordAsync(s.Community, expenseId,
                s.User, proposed.Id, "Import incorrecte", proposed, default);
            Assert.Equal(Failure.Conflict, blocked.Error);
            Assert.Null(await expenses.GetAsync(s.Community, proposed.Id, s.User, default));
        }
        foreach (var expenseId in new[] { first, second })
        {
            var classified = await new ExpenseCorrectionRepository(db).RecordAsync(s.Community, expenseId,
                s.User, Guid.NewGuid(), "Concepte", null, default, 0, new(s.Category, "Aigua de desembre"));
            Assert.Equal(expenseId, classified.Value);
            var revised = (await expenses.GetAsync(s.Community, expenseId, s.User, default))!;
            Assert.Equal("Aigua de desembre", revised.Description);
            Assert.Equal(new DateOnly(2026, 12, 1), revised.Date);
            Assert.Equal("10.00", revised.Amount);
            Assert.Single(revised.Payments!);
        }
        var reconciled = await Summary();
        Assert.Equal(Failure.Conflict, (await new ExpenseCorrectionRepository(db).RecordAsync(s.Community, second, s.User, Guid.NewGuid(), "Error", null, default)).Error);
        Assert.Equal(new DateOnly(2026, 12, 10), reconciled.LastMovement);
        Assert.Equal("-15.00", reconciled.Net);
        Assert.Equal(2, reconciled.Pending);
        var paid = (await repo.ReadAsync(key, s.User, new(), default)).Value!;
        Assert.Equal("0.00", paid.Available);
        Assert.Equal(2, paid.History.Count);
        Assert.All(paid.History, entry => Assert.Equal(batch, entry.Batch));
        Assert.Empty((await expenses.GetAsync(s.Community, first, s.User, default))!.StatementLinks!);
        Assert.Equal("Paid", (await service.RowAsync(s.Community, batch, key.Row, default)).Value!.Status);
        Assert.Equal("0.00", (await expenses.GetAsync(s.Community, first, s.User, default))!.Remaining);
        Assert.Equal("5.00", (await expenses.GetAsync(s.Community, second, s.User, default))!.Remaining);
        Assert.Equal(Failure.Conflict, (await service.ReviewAsync(s.Community, batch, key.Row, new(1, "Ignore", null, null, false, null), default)).Error);
        Assert.Equal(Failure.NotFound, (await new BankReturnRepository(db, TimeProvider.System).ReviewAsync(key, s.User, new(), default)).Error);
        var last = key with { Row = rows[1].Id };
        Assert.Null((await service.ReviewAsync(s.Community, batch, last.Row, new(1, "Link", null, second, false, null), default)).Error);
        Assert.Equal("5.00", (await expenses.GetAsync(s.Community, second, s.User, default))!.Remaining);
        Assert.Null((await repo.PayAsync(last, s.User, new(Guid.NewGuid(), 0, [new(second, "5", "5.00")], false), default)).Error);
        Assert.Equal("0.00", (await expenses.GetAsync(s.Community, second, s.User, default))!.Remaining);
        var payment = paid.History.Single(h => h.Expense == second);
        Assert.Equal(Failure.NotFound, (await repo.ReverseAsync(key, s.Member, payment.Id, "Error", default)).Error);
        Assert.Equal(Failure.Conflict, (await repo.ReverseAsync(last, s.User, payment.Id, "Error", default)).Error);
        Assert.Null((await repo.ReverseAsync(key, s.User, payment.Id, "Error", default)).Error);
        Assert.Null((await repo.ReverseAsync(key, s.User, payment.Id, "Error", default)).Error);
        var reopened = (await expenses.GetAsync(s.Community, second, s.User, default))!;
        Assert.Equal("5.00", reopened.Remaining);
        var origin = Assert.Single(reopened.StatementLinks!);
        Assert.Equal(last.Batch, origin.Batch);
        Assert.Equal(last.Row, origin.Row);
        Assert.Null(await expenses.GetAsync(s.Community, second, s.Member, default));
        Assert.Null(await expenses.GetAsync(s.Other, second, s.User, default));
        Assert.Single(reopened.Payments!, h => h.Reason == "Error");
        Assert.Equal("PartPaid", (await service.RowAsync(s.Community, batch, key.Row, default)).Value!.Status);
        Assert.Equal("5.00", (await repo.ReadAsync(key, s.User, new(), default)).Value!.Available);
        var duplicateBatch = (await service.UploadAsync(s.Community, s.Account,
            Csv("2026-12-09;Final;-5;R2;EUR\n"), Mapping, default)).Value!.BatchId;
        var duplicate = (await service.RowsAsync(s.Community, duplicateBatch, new(), default)).Value!.Items.Single();
        var dashboard = new FinanceDashboardRepository(db, new TreasuryClock());
        Assert.Null(await dashboard.ReadAsync(s.Community, s.Member, default));
        var empty = Assert.IsType<FinanceDashboard>(await dashboard.ReadAsync(s.Other, s.User, default));
        Assert.Empty(empty.Accounts);
        Assert.Empty(empty.Flows);
        Assert.Empty(empty.Spending);
        var overview = Assert.IsType<FinanceDashboard>(await dashboard.ReadAsync(s.Community, s.User, default));
        Assert.Null(overview.Budget);
        Assert.Null(Assert.Single(overview.Accounts).Amount);
        Assert.Equal(1, overview.Expenses.Count);
        Assert.Equal(5m, decimal.Parse(overview.Expenses.Amount, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("20.00", Assert.Single(overview.Spending).Amount);
        Assert.Equal(new MonthlyFlow(new(2026, 12, 1), "0", "15.00", 3), Assert.Single(overview.Flows));
        var afterOverlap = await Summary();
        Assert.Equal("-15.00", afterOverlap.Net);
        Assert.Equal(reconciled.LastMovement, afterOverlap.LastMovement);
        Assert.Equal(3, afterOverlap.Pending);
        var closings = new TreasuryService(new Current(s.User), treasury);
        var closing = new ConfirmClosing(new(2026, 12, 8), "-123.45", 0);
        Assert.Equal(Failure.NotFound, (await new TreasuryService(new Current(s.Member), treasury)
            .ConfirmAsync(s.Community, s.Account, closing, default)).Error);
        Assert.Equal(Failure.NotFound, (await closings.ConfirmAsync(s.Other, s.Account, closing, default)).Error);
        async Task<Outcome<int>> Confirm(ConfirmClosing input) =>
            await closings.ConfirmAsync(s.Community, s.Account, input, default);
        Assert.Equal(Failure.Invalid, (await Confirm(closing with { Amount = "1.111" })).Error);
        Assert.Equal(Failure.Invalid, (await Confirm(closing with { Date = new(2026, 12, 13) })).Error);
        Assert.Equal(1, (await Confirm(closing)).Value);
        Assert.Equal(1, (await Confirm(closing)).Value);
        Assert.Equal(Failure.Conflict, (await Confirm(closing with { Amount = "999" })).Error);
        Assert.Equal(Failure.Invalid, (await Confirm(closing with { ExpectedRevision = 1, Date = new(2026, 12, 7) })).Error);
        var updated = Assert.IsType<FinanceDashboard>(await dashboard.ReadAsync(s.Community, s.User, default));
        Assert.Equal("-123.45", Assert.Single(updated.Accounts).Amount);
        Assert.Equal(overview.Flows, updated.Flows);
        var closed = await Summary();
        Assert.Equal("-123.45", closed.Balance);
        Assert.Equal(closing.Date, closed.ClosingDate);
        Assert.Equal("-5.00", closed.Net);
        Assert.Equal(2, (await Confirm(closing with { ExpectedRevision = 1, Amount = "0.00" })).Value);
        Assert.Equal("0.00", (await Summary()).Balance);
        await service.UploadAsync(s.Community, s.Account, Csv("2026-11-02;Antic;100;R8;EUR\n"), Mapping, default);
        Assert.Equal(closing.Date, (await Summary()).ClosingDate);
        Assert.Equal("-5.00", (await Summary()).Net);
        var duplicateKey = new DebitKey(s.Community, duplicateBatch, duplicate.Id);
        var retry = new ExpensePaymentInput(Guid.NewGuid(), 0, [new(second, "5.00", "5.00")], false);
        Assert.True((await repo.ReadAsync(duplicateKey, s.User, new(), default)).Value!.Duplicate);
        Assert.Equal(Failure.Conflict, (await repo.PayAsync(duplicateKey, s.User, retry, default)).Error);
        Assert.Null((await repo.PayAsync(duplicateKey, s.User, retry with { AcknowledgeDuplicate = true }, default)).Error);
        Assert.Equal(Failure.Conflict, (await repo.PayAsync(key, s.User, retry with { RequestId = Guid.NewGuid(), Revision = 3 }, default)).Error);
        Assert.Equal(2, await db.Expenses.CountAsync());
    }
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
        Assert.Equal(Failure.Conflict, (await new ExpenseCorrectionRepository(db).RecordAsync(s.Community, manual.Id, s.User, Guid.NewGuid(), "Error", null, default)).Error);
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
    public async Task SuggestsConsistentHistoryAndOnlyRemembersAnExplicitlyConfirmedCategory()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var setup = await Seed(db);
        var otherCategory = new ExpenseCategory(setup.Community, Guid.NewGuid(), "Manteniment", null);
        db.ExpenseCategories.Add(otherCategory);
        await db.SaveChangesAsync();
        var service = Service(db, setup);
        var uploaded = (await service.UploadAsync(setup.Community, setup.Account, Csv(
            "2026-12-01;Companyia Exemple;-12;A;EUR\n" +
            "2026-12-02;COMPANYIA   EXEMPLE;-13;B;EUR\n" +
            "2026-12-03;Companyia exemple;-14;C;EUR\n" +
            "2026-12-04;Companyia Exemple;-15;D;EUR\n" +
            "2026-12-05;Companyia Exemple;16;E;EUR\n" +
            "2026-12-06;Companyia Exemple Reemborsament;-17;F;EUR\n" +
            "2026-12-07;Companyia Exemple;-18;G;EUR\n"), Mapping, default)).Value!;
        var rows = (await service.RowsAsync(setup.Community, uploaded.BatchId, new(), default)).Value!.Items;
        Task<Outcome<RowReview>> Read(int index) =>
            service.RowAsync(setup.Community, uploaded.BatchId, rows[index].Id, default);
        Task<Outcome<RowReview>> Create(int index, Guid category, bool remember = false) =>
            service.ReviewAsync(setup.Community, uploaded.BatchId, rows[index].Id,
                new(1, "Create", category, null, false, null, remember), default);

        Assert.Null((await Read(0)).Value!.CategorySuggestion);
        Assert.Null((await Create(0, setup.Category)).Error);
        Assert.Equal(new StatementCategorySuggestion(setup.Category, "Aigua", "History"), (await Read(1)).Value!.CategorySuggestion);
        Assert.Null((await Create(1, otherCategory.Id)).Error);
        Assert.Null((await Read(2)).Value!.CategorySuggestion);
        Assert.Equal(Failure.NotFound, (await Create(2, setup.ForeignCategory, true)).Error);
        Assert.Null((await Create(2, otherCategory.Id, true)).Error);
        Assert.Null((await Create(2, otherCategory.Id, true)).Error);
        Assert.Equal(Failure.Conflict, (await Create(2, otherCategory.Id)).Error);
        Assert.Equal(new StatementCategorySuggestion(otherCategory.Id, "Manteniment", "Rule"), (await Read(3)).Value!.CategorySuggestion);
        Assert.Null((await Read(4)).Value!.CategorySuggestion);
        Assert.Null((await Read(5)).Value!.CategorySuggestion);
        Assert.Equal(3, await db.Expenses.CountAsync());
        Assert.Equal("Pending", (await Read(3)).Value!.Status);

        var repository = new StatementRepository(db);
        Assert.Null(await repository.RowAsync(setup.Community, uploaded.BatchId, rows[3].Id, setup.Member, default));
        Assert.Null(await repository.RowAsync(setup.Other, uploaded.BatchId, rows[3].Id, setup.User, default));

        Assert.Null((await Create(3, setup.Category, true)).Error);
        Assert.Equal(new StatementCategorySuggestion(setup.Category, "Aigua", "Rule"), (await Read(6)).Value!.CategorySuggestion);
        Assert.Equal(2, await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM statement_category_rules WHERE community={setup.Community}
            """).SingleAsync());
    }

    [PostgresFact]
    public async Task MappedEmitterRecognizesChangingInvoiceDescriptionsAndKeepsConceptRulesSeparate()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var setup = await Seed(db);
        var service = Service(db, setup);
        using var csv = new MemoryStream(Encoding.UTF8.GetBytes(
            "Data;Concepte;Import;Referencia;Moneda;Emissor\n" +
            "2026-12-01;Factura 712;-21;A;EUR;Companyia Exemple\n" +
            "2026-12-02;Factura 801;-22;B;EUR;COMPANYIA   EXEMPLE\n" +
            "2026-12-03;Factura 712;-23;C;EUR;Altres serveis\n" +
            "2026-12-04;Companyia Exemple;-24;D;EUR;\n"));
        var batch = (await service.UploadAsync(setup.Community, setup.Account, csv, Mapping with { EmitterColumn = 5 }, default)).Value!;
        var rows = (await service.RowsAsync(setup.Community, batch.BatchId, new(), default)).Value!.Items;
        Assert.Equal("Companyia Exemple", rows[0].Emitter);
        Assert.Null((await service.ReviewAsync(setup.Community, batch.BatchId, rows[0].Id,
            new(1, "Create", setup.Category, null, false, null, true), default)).Error);
        var second = (await service.RowAsync(setup.Community, batch.BatchId, rows[1].Id, default)).Value!;
        Assert.Equal(new StatementCategorySuggestion(setup.Category, "Aigua", "Rule"), second.CategorySuggestion);
        Assert.Equal("Pending", second.Status);
        foreach (var row in rows.Skip(2))
            Assert.Null((await service.RowAsync(setup.Community, batch.BatchId, row.Id, default)).Value!.CategorySuggestion);
    }

    [PostgresFact]
    public async Task OriginalExpensesSurviveDirectUpdatesAndDeletesForBothOrigins()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var s = await Seed(db);
        var repo = new ExpenseRepository(db);
        foreach (var origin in new[] { "Manual", "Statement" })
        {
            var id = Guid.NewGuid();
            var expense = new Expense(s.Community, id, s.Category, new(2026, 12, 8), "Aigua", "120.01", s.User, Now, origin);
            Assert.Equal(FinancialWriteStatus.Written, (await repo.CreateAsync(expense, default)).Status);
            var update = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE "Expenses" SET "Amount"=100 WHERE "CommunityId"={s.Community} AND "Id"={id}
                """));
            var delete = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM "Expenses" WHERE "CommunityId"={s.Community} AND "Id"={id}
                """));
            Assert.Equal(PostgresErrorCodes.CheckViolation, update.SqlState);
            Assert.Equal(PostgresErrorCodes.CheckViolation, delete.SqlState);
            var original = Assert.IsType<ExpenseDetails>(await repo.GetAsync(s.Community, id, s.User, default));
            Assert.Equal("120.01", original.Amount);
            Assert.Equal(origin, original.Origin);
        }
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
    [PostgresFact]
    public async Task FinancialIndicatorsCompareConfirmedBalancesAndFlagRepeatedMovementsPerYear()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var s = await Seed(db);
        DateOnly start = new(2025, 4, 1), end = new(2026, 3, 31), current = end.AddDays(1);
        FinancialIndicatorService Indicators(Guid user) => new(new Current(user),
            new YearEndRepository(db, new TreasuryClock()), new FinancialIndicatorReader(db, new TreasuryClock()));
        Assert.Equal(Failure.NotFound, (await Indicators(s.User).ReadAsync(s.Community, null, default)).Error);
        var budgets = new BudgetRepository(db);
        foreach (var year in new[] { start, current })
            await budgets.SaveAsync(s.Community, year, new(year.AddYears(1).AddDays(-1), 0, null,
                [new(s.Category, "100.00")]), s.User, default);
        var import = Service(db, s);
        var first = (await import.UploadAsync(s.Community, s.Account,
            Csv("2025-03-31;Abans;1.00;A;EUR\n2025-05-01;Quota;100.00;Q;EUR\n2025-06-01;Llum;-30.00;L;EUR\n" +
                "2025-06-01;Llum;-30.00;L;EUR\n2025-07-01;Ignorat;-999.00;I;EUR\n2025-08-01;Error;NA;E;EUR\n"),
            Mapping, default)).Value!.BatchId;
        var ignored = (await import.RowsAsync(s.Community, first, new(), default)).Value!.Items.Single(r => r.Description == "Ignorat");
        Assert.Null((await import.ReviewAsync(s.Community, first, ignored.Id, new(1, "Ignore", null, null, false, "Duplicat"), default)).Error);
        var light = (await import.RowsAsync(s.Community, first, new(), default)).Value!.Items.First(r => r.Description == "Llum");
        var lightExpense = Guid.NewGuid();
        await new ExpenseRepository(db).CreateAsync(new(s.Community, lightExpense, s.Category, new(2025, 6, 1), "Llum", "30.00", s.User, Now, "Manual"), default);
        Assert.Null((await new ExpensePaymentRepository(db).PayAsync(new DebitKey(s.Community, first, light.Id), s.User,
            new(Guid.NewGuid(), 0, [new(lightExpense, "30.00", "30.00")], true), default)).Error);
        Assert.Null((await import.UploadAsync(s.Community, s.Account,
            Csv("2025-05-01;Quota;100.00;Q;EUR\n2026-03-31;Final;-5.00;F;EUR\n"), Mapping, default)).Error);
        var treasury = new TreasuryRepository(db, new TreasuryClock());
        Assert.Equal(1, (await treasury.ConfirmAsync(s.Community, s.Account, s.User, start.AddDays(-1), 40m, 0, default)).Value);
        Assert.Equal(2, (await treasury.ConfirmAsync(s.Community, s.Account, s.User, start.AddDays(-1), 50m, 1, default)).Value);
        Assert.Equal(3, (await treasury.ConfirmAsync(s.Community, s.Account, s.User, end, 185m, 2, default)).Value);

        var past = (await Indicators(s.User).ReadAsync(s.Community, start, default)).Value!;
        Assert.Equal((start, end, end, false), (past.Start, past.End, past.CutOff, past.Closed));
        var account = Assert.Single(past.Accounts);
        Assert.Equal((5, 1), (account.Movements, account.Errors));
        Assert.Equal(("50.00", "185.00", "135.00", "0.00"),
            (account.OpeningBalance, account.ClosingBalance, account.NetMovement, account.Difference));
        Assert.Equal(end, account.MovementsUntil);
        Assert.NotNull(account.LastImportAt);
        Assert.Equal(2, account.DuplicateGroups);
        Assert.Equal(["Quota", "Llum"], account.Duplicates.Select(d => d.Description));

        async Task<PageWindow<IndicatorRow>> Rows(IndicatorRowKind kind, PageQuery? page = null) =>
            (await Indicators(s.User).RowsAsync(s.Community, s.Account, start, kind, page ?? new(), default)).Value!;
        Assert.Equal(["Quota", "Quota", "Llum", "Llum", "Final"],
            (await Rows(IndicatorRowKind.Movements)).Items.Select(r => r.Description));
        var pending = (await Rows(IndicatorRowKind.Pending)).Items;
        Assert.Equal(4, account.Pending);
        Assert.Equal(account.Pending, pending.Count);
        Assert.DoesNotContain(pending, r => r.Id == light.Id);
        var error = Assert.Single((await Rows(IndicatorRowKind.Errors)).Items);
        Assert.Equal(("Error", (string?)null), (error.Description, error.Amount));
        Assert.NotEmpty(error.Errors);
        Assert.Equal(["Quota", "Quota", "Llum", "Llum"], (await Rows(IndicatorRowKind.Duplicates)).Items.Select(r => r.Description));
        var firstPage = await Rows(IndicatorRowKind.Movements, new(1, 3));
        var secondPage = await Rows(IndicatorRowKind.Movements, new(2, 3));
        Assert.Equal((3, true, 2, false), (firstPage.Items.Count, firstPage.HasNext, secondPage.Items.Count, secondPage.HasNext));
        Assert.Empty(firstPage.Items.Select(r => r.Id).Intersect(secondPage.Items.Select(r => r.Id)));
        Assert.Equal(Failure.NotFound, (await Indicators(s.User).RowsAsync(s.Community, Guid.NewGuid(), start, IndicatorRowKind.Movements, new(), default)).Error);
        Assert.Equal(Failure.NotFound, (await Indicators(s.Member).RowsAsync(s.Community, s.Account, start, IndicatorRowKind.Movements, new(), default)).Error);
        Assert.Equal(Failure.NotFound, (await Indicators(s.User).RowsAsync(s.Other, s.Account, start, IndicatorRowKind.Movements, new(), default)).Error);

        var now = (await Indicators(s.User).ReadAsync(s.Community, null, default)).Value!;
        Assert.Equal((current, new DateOnly(2026, 12, 12)), (now.Start, now.CutOff));
        var open = Assert.Single(now.Accounts);
        Assert.Equal(("185.00", null, "0.00", null), (open.OpeningBalance, open.ClosingBalance, open.NetMovement, open.Difference));
        Assert.Null(open.MovementsUntil);

        Assert.Equal(Failure.NotFound, (await Indicators(s.Member).ReadAsync(s.Community, null, default)).Error);
        Assert.Equal(Failure.NotFound, (await Indicators(s.Member).ReadAsync(s.Community, start, default)).Error);
        Assert.Equal(Failure.NotFound, (await Indicators(s.User).ReadAsync(s.Other, start, default)).Error);
    }

    [PostgresFact]
    public async Task FinancialIndicatorsServeTheChosenYearOfTheCommunityOnlyWhileAccessLasts()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var s = await Seed(db);
        DateOnly closed = new(2025, 4, 1), open = closed.AddYears(1), foreign = new(2024, 1, 1);
        var clock = new TreasuryClock();
        FinancialIndicatorService Indicators(Guid user) => new(new Current(user),
            new YearEndRepository(db, clock), new FinancialIndicatorReader(db, clock));
        var budgets = new BudgetRepository(db);
        foreach (var start in new[] { closed, open })
            Assert.Equal(1, (await budgets.SaveAsync(s.Community, start, new(start.AddYears(1).AddDays(-1), 0, null,
                [new(s.Category, "100.00")]), s.User, default)).Value);
        Assert.Equal(1, (await budgets.SaveAsync(s.Other, foreign, new(new(2024, 12, 31), 0, null,
            [new(s.ForeignCategory, "100.00")]), s.User, default)).Value);
        await budgets.ApproveAsync(s.Community, closed, new(1, closed, closed, "Acta", null), s.User, default);
        var years = new YearEndService(new Current(s.User), new YearEndRepository(db, clock));
        var review = (await years.ReviewAsync(s.Community, closed, default)).Value!;
        Assert.Null((await years.CloseAsync(s.Community, closed, new(Guid.NewGuid(), review.Fingerprint, "Acta", true), default)).Error);

        var standard = (await Indicators(s.User).ReadAsync(s.Community, null, default)).Value!;
        Assert.Equal((open, new DateOnly(2027, 3, 31), new DateOnly(2026, 12, 12), false),
            (standard.Start, standard.End, standard.CutOff, standard.Closed));
        var past = (await Indicators(s.User).ReadAsync(s.Community, closed, default)).Value!;
        Assert.Equal((closed, new DateOnly(2026, 3, 31), new DateOnly(2026, 3, 31), true),
            (past.Start, past.End, past.CutOff, past.Closed));
        var account = Assert.Single(past.Accounts);
        Assert.Equal((0, (DateOnly?)null, "0.00"), (account.Movements, account.MovementsUntil, account.NetMovement));
        Assert.Equal(((string?)null, (string?)null, (string?)null),
            (account.OpeningBalance, account.ClosingBalance, account.Difference));
        var rows = (await Indicators(s.User).RowsAsync(s.Community, s.Account, closed, IndicatorRowKind.Movements, new(), default)).Value!;
        Assert.Empty(rows.Items);

        Assert.Equal(Failure.NotFound, (await Indicators(s.User).ReadAsync(s.Community, closed.AddDays(1), default)).Error);
        Assert.Equal(Failure.NotFound, (await Indicators(s.User).RowsAsync(s.Community, s.Account, closed.AddDays(1),
            IndicatorRowKind.Movements, new(), default)).Error);
        Assert.NotNull((await Indicators(s.User).ReadAsync(s.Other, foreign, default)).Value);
        Assert.Equal(Failure.NotFound, (await Indicators(s.User).ReadAsync(s.Community, foreign, default)).Error);
        Assert.Equal(Failure.NotFound, (await Indicators(s.User).RowsAsync(s.Community, s.Account, foreign,
            IndicatorRowKind.Movements, new(), default)).Error);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "CommunityMemberships" SET "IsAdministrator"=false WHERE "CommunityId"={s.Community} AND "UserId"={s.User}
            """);
        Assert.Equal(Failure.NotFound, (await Indicators(s.User).ReadAsync(s.Community, null, default)).Error);
        Assert.Equal(Failure.NotFound, (await Indicators(s.User).ReadAsync(s.Community, closed, default)).Error);
        Assert.Equal(Failure.NotFound, (await Indicators(s.User).RowsAsync(s.Community, s.Account, closed,
            IndicatorRowKind.Movements, new(), default)).Error);
    }
    private sealed class Access(Guid community) : ICommunityAccessPolicy { public Task<bool> CanReadAsync(Guid id, CancellationToken ct) => Task.FromResult(id == community); public Task<bool> CanAdministerAsync(Guid id, CancellationToken ct) => Task.FromResult(id == community); }
    private sealed class Current(Guid user) : ICurrentAccount { public Guid? UserId => user; public bool IsAuthenticated => true; public Task<Account?> GetAsync(CancellationToken ct) => Task.FromResult<Account?>(null); }
    private sealed class TreasuryClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
    }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
}
