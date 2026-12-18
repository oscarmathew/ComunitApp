using System.IO.Compression;
using System.Text;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Finance;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ComunitApp.Api.Tests;

// Year export audit (docs/AUDITORIA-EXPORTACIO-EXERCICI.md): standard field list (E1), event identity (E2),
// separate registration and undo rows (E3), error rows (E4) and ZIP dates outside 1980–2107 (E6).
public sealed class YearEndExportTests
{
    private sealed class SignedIn(Guid id) : ICurrentAccount
    {
        public Guid? UserId => id;
        public bool IsAuthenticated => true;
        public Task<Account?> GetAsync(CancellationToken ct) => Task.FromResult<Account?>(new(id, false));
    }

    private static string Id(Guid id) => id.ToString("D");

    private static Dictionary<string, string> RawText(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip));
        return archive.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var reader = new StreamReader(e.Open(), Encoding.UTF8);
            return reader.ReadToEnd();
        });
    }

    [PostgresFact]
    public async Task StandardExportOmitsEveryFreeTextFieldAndKeepsEachLinkAndErrorRowIdentifiable()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var scope = await SepaBatchSchemaTests.SeedAsync(fixture);
        await using var db = fixture.Context();
        var admin = scope.Admin;
        var bank = await db.BankAccounts.SingleAsync(b => b.CommunityId == scope.Community && b.Name == "Cobrament");
        var category = await db.ExpenseCategories.Where(c => c.CommunityId == scope.Community).Select(c => c.Id).SingleAsync();
        var batch = new StatementBatch(scope.Community, bank.Id, Guid.NewGuid(), Guid.NewGuid().ToString("N") +
            Guid.NewGuid().ToString("N"), new string('b', 64), admin, DateTimeOffset.UtcNow);
        var number = 1;
        StatementImportRow Row(DateOnly? date, string amount, string[]? errors = null) =>
            new(scope.Community, batch.Id, Guid.NewGuid(), ++number, date, date, $"MARK-CONCEPT-{number}", amount,
                $"MARK-REFERENCE-{number}", errors ?? [], $"MARK-ISSUER-{number}");
        var payX = Row(new(2027, 3, 1), "-100.00");
        var creditOne = Row(new(2027, 3, 2), "5.00");
        var creditTwo = Row(new(2027, 3, 2), "5.00");
        var fromStatement = Row(new(2027, 3, 3), "-40.00");
        var payZ = Row(new(2027, 3, 3), "-50.00");
        var firstPart = Row(new(2027, 3, 4), "30.00");
        var secondPart = Row(new(2027, 3, 4), "20.00");
        var returnOne = Row(new(2027, 3, 5), "-30.00");
        var returnTwo = Row(new(2027, 3, 6), "-20.00");
        var undone = Row(new(2027, 3, 7), "15.00");
        var broken = Row(new(2027, 3, 8), "MARK-AMOUNT", ["statement.amount.invalid"]);
        var undated = Row(null, "-1.00", ["statement.date.invalid"]);
        StatementImportRow[] rows = [payX, creditOne, creditTwo, fromStatement, payZ, firstPart, secondPart, returnOne,
            returnTwo, undone, broken, undated];
        Assert.Equal(FinancialWriteStatus.Written, (await new StatementRepository(db).StoreAsync(batch, rows, default)).Status);
        DebitKey Debit(StatementImportRow row) => new(scope.Community, batch.Id, row.Id);
        StatementCredit Credit(StatementImportRow row) => new(scope.Community, batch.Id, row.Id);

        // Invoices with marked descriptions: X gets two equal supplier credits, Z a payment that is undone.
        var expenses = new ExpenseRepository(db);
        Guid invoiceX = Guid.NewGuid(), invoiceZ = Guid.NewGuid();
        await expenses.CreateAsync(new(scope.Community, invoiceX, category, new(2027, 2, 10), "MARK-DESCRIPTION-X",
            "100.00", admin, DateTimeOffset.UtcNow, "Manual"), default);
        await expenses.CreateAsync(new(scope.Community, invoiceZ, category, new(2027, 2, 11), "MARK-DESCRIPTION-Z",
            "50.00", admin, DateTimeOffset.UtcNow, "Manual"), default);
        var payments = new ExpensePaymentRepository(db);
        async Task<Guid> Pay(StatementImportRow row, Guid invoice, string amount)
        {
            var revision = (await payments.ReadAsync(Debit(row), admin, new(), default)).Value!.Revision;
            Assert.Null((await payments.PayAsync(Debit(row), admin,
                new(Guid.NewGuid(), revision, [new(invoice, amount, amount)], false), default)).Error);
            return (await payments.ReadAsync(Debit(row), admin, new(), default)).Value!.History.Single().Id;
        }
        var paymentX = await Pay(payX, invoiceX, "100.00");
        var paymentZ = await Pay(payZ, invoiceZ, "50.00");
        Assert.Null((await payments.ReverseAsync(Debit(payZ), admin, paymentZ, "MARK-PAYMENT-UNDO", default)).Error);

        var credits = new SupplierCreditRepository(db);
        async Task<Guid> CreditX(StatementImportRow row, string reason)
        {
            var review = (await credits.ReviewAsync(Credit(row), admin, new(), default)).Value!;
            var available = review.Options.Items.Single(o => o.Id == invoiceX).Available;
            var request = Guid.NewGuid();
            Assert.Null((await credits.RecordAsync(Credit(row), admin,
                new(request, review.Revision, invoiceX, "5.00", available, false, reason, true), default)).Error);
            return request;
        }
        var firstCredit = await CreditX(creditOne, "MARK-CREDIT-1");
        var secondCredit = await CreditX(creditTwo, "MARK-CREDIT-2");
        Assert.Null((await credits.ReverseAsync(Credit(creditTwo), admin, secondCredit, "MARK-CREDIT-UNDO", default)).Error);

        // The statement concept becomes the expense description when an expense is created from a bank row.
        var statements = new StatementRepository(db);
        var created = await statements.ReviewAsync(scope.Community, batch.Id, fromStatement.Id, admin,
            new(1, "Create", category, null, true, "MARK-NOTE"), DateTimeOffset.UtcNow, default);
        Assert.Equal(FinancialWriteStatus.Written, created.Status);
        Assert.Equal("MARK-CONCEPT-5", await db.Expenses.Where(e => e.Id == created.Value!.ExpenseId)
            .Select(e => e.Description).SingleAsync());

        // Two partial payments of the assessment; each return must point to the allocation it reverses.
        var collections = new CollectionRepository(db);
        async Task<Guid> Allocate(StatementImportRow row, string amount)
        {
            var review = (await collections.CandidatesAsync(Credit(row), admin, new(), default)).Value!;
            var receipt = review.Items.Single(i => i.Id == scope.Assessment);
            Assert.Null((await collections.AllocateAsync(Credit(row), admin, new(Guid.NewGuid(), review.Revision,
                [new(receipt.Id, receipt.PropertyId, receipt.Kind, receipt.Version, amount, receipt.Remaining)]), default)).Error);
            return (await collections.CandidatesAsync(Credit(row), admin, new(), default)).Value!.History.Single().Id;
        }
        var allocationOne = await Allocate(firstPart, "30.00");
        var allocationTwo = await Allocate(secondPart, "20.00");
        var returns = new BankReturnRepository(db, TimeProvider.System);
        Guid bankReturnOne = Guid.NewGuid(), bankReturnTwo = Guid.NewGuid();
        Assert.Null((await returns.RegisterAsync(Debit(returnOne), admin,
            new(bankReturnOne, allocationOne, "MARK-RETURN-1", null, false), default)).Error);
        Assert.Null((await returns.CancelAsync(Debit(returnOne), admin, bankReturnOne, "MARK-RETURN-UNDO", default)).Error);
        Assert.Null((await returns.RegisterAsync(Debit(returnTwo), admin,
            new(bankReturnTwo, allocationTwo, "MARK-RETURN-2", null, false), default)).Error);
        var allocationUndone = await Allocate(undone, "15.00");
        Assert.Null((await collections.ReverseAsync(Credit(undone), admin, allocationUndone, "MARK-ALLOCATION-UNDO", default)).Error);

        var exporter = new YearEndExportService(new SignedIn(admin), new YearEndRepository(db, TimeProvider.System),
            new YearEndExportWriter());
        var file = (await exporter.ExportAsync(scope.Community, SepaBatchSchemaTests.Start, default)).Value!;
        Assert.EndsWith("-provisional.zip", file.FileName);

        // E1: no marker, payer, holder, IBAN or account holder's name in any file, headers included.
        var raw = RawText(file.Content);
        Assert.Equal(7, raw.Count);
        foreach (var (name, text) in raw)
            foreach (var forbidden in new[] { "MARK", "Marcel", "Fictici", "Derrama fictícia", "Account fixture", "Arxiu fictici",
                "ES44", "ES14", "Descripció", "Motiu", "Acord", "Tancat per" })
                Assert.False(text.Contains(forbidden, StringComparison.Ordinal), $"{name} contains {forbidden}");
        var files = CsvZip.Read(file.Content);
        var expenseRows = files["despeses.csv"].Skip(1).ToList();
        Assert.Contains(expenseRows, r => r[0] == Id(created.Value!.ExpenseId!.Value) && r[3] == "Extracte" && r[4] == "40,00");

        // E2: each event keeps its own ID; the two equal credits differ by event and by credit line.
        var trace = files["traca.csv"];
        Assert.Equal(["ID de l’esdeveniment", "Acció", "Tipus", "Moviment", "Data bancària", "Període", "Destí", "ID destí",
            "Destí inclòs al ZIP", "Línia afectada", "Línia inclosa al ZIP", "Operació d’origen", "Import (EUR)",
            "Registrat (UTC)", "Registrat després del tancament"], trace[0]);
        var events = trace.Skip(1).ToList();
        string[] Single(Guid id, string action) => events.Single(r => r[0] == Id(id) && r[1] == action);
        var credited = new[] { firstCredit, secondCredit }.Select(id => Single(id, "Registre")).ToList();
        Assert.All(credited, r => Assert.Equal(["Abonament de proveïdor", "Despesa", Id(invoiceX), "Sí"],
            r.Where((_, i) => i is 2 or 6 or 7 or 8)));
        Assert.Equal([Id(creditOne.Id), Id(firstCredit), "Sí"], credited[0].Where((_, i) => i is 3 or 9 or 10));
        // The undone credit is no longer an active expense line, but its ID still identifies the link.
        Assert.Equal([Id(creditTwo.Id), Id(secondCredit), "No"], credited[1].Where((_, i) => i is 3 or 9 or 10));
        Assert.Equal(["Abonament de proveïdor", "-5,00"],
            expenseRows.Single(r => r[0] == Id(firstCredit)).Where((_, i) => i is 3 or 4));
        Assert.DoesNotContain(expenseRows, r => r[0] == Id(secondCredit));
        Assert.Equal(["Pagament de despesa", Id(payX.Id), Id(invoiceX), Id(invoiceX), "", "100,00"],
            Single(paymentX, "Registre").Where((_, i) => i is 2 or 3 or 7 or 9 or 11 or 12));
        foreach (var (allocation, row) in new[] { (allocationOne, firstPart), (allocationTwo, secondPart) })
            Assert.Equal(["Cobrament de rebut", Id(row.Id), "Derrama", Id(scope.Assessment), "Sí", ""],
                Single(allocation, "Registre").Where((_, i) => i is 2 or 3 or 6 or 7 or 8 or 11));
        Assert.Equal(["Devolució de rebut", Id(returnOne.Id), Id(scope.Assessment), Id(allocationOne), "30,00"],
            Single(bankReturnOne, "Registre").Where((_, i) => i is 2 or 3 or 7 or 11 or 12));
        Assert.Equal(["Devolució de rebut", Id(returnTwo.Id), Id(scope.Assessment), Id(allocationTwo), "20,00"],
            Single(bankReturnTwo, "Registre").Where((_, i) => i is 2 or 3 or 7 or 11 or 12));

        // E3: each undo is its own row with the same event ID and its own instant; registrations stay as they were.
        var undoneEvents = new[] { secondCredit, paymentZ, bankReturnOne, allocationUndone };
        Assert.Equal(undoneEvents.Select(Id).Order(), events.Where(r => r[1] == "Anul·lació").Select(r => r[0]).Order());
        foreach (var id in undoneEvents)
        {
            var (registered, reversed) = (Single(id, "Registre"), Single(id, "Anul·lació"));
            Assert.Equal(registered.Where((_, i) => i is not (1 or 13)), reversed.Where((_, i) => i is not (1 or 13)));
            Assert.True(string.CompareOrdinal(registered[13], reversed[13]) <= 0);
            Assert.True(events.IndexOf(registered) < events.IndexOf(reversed));
        }
        Assert.DoesNotContain(events, r => r[1] == "Anul·lació" && r[0] == Id(bankReturnTwo));
        Assert.All(events, r => Assert.Equal("", r[14]));

        // E4: error rows are labelled, undated errors stay out, and the account counts match the detail.
        var movements = files["moviments.csv"].Skip(1).ToList();
        Assert.Equal(["No disponible", "Amb error", "statement.amount.invalid"],
            movements.Single(r => r[0] == Id(broken.Id)).Where((_, i) => i is 5 or 6 or 7));
        Assert.DoesNotContain(movements, r => r[0] == Id(undated.Id));
        Assert.All(movements.Where(r => r[0] != Id(broken.Id)), r => Assert.Equal(("Vàlid", ""), (r[6], r[7])));
        var account = files["comptes.csv"].Single(r => r[0] == "Cobrament");
        Assert.Equal(movements.Count(r => r[1] == "Cobrament" && r[6] == "Vàlid").ToString(), account[1]);
        Assert.Equal(movements.Count(r => r[1] == "Cobrament" && r[6] == "Amb error").ToString(), account[3]);
        Assert.Equal(("1", "1"), (account[3], account[4]));
        Assert.Equal(rows.Length - 1, movements.Count);
        Assert.StartsWith("moviments.csv conté les files no ignorades", files["resum.csv"].Single(r => r[0] == "Regla dels moviments")[1]);
    }

    private static YearEndReview Review(DateOnly start, DateOnly end, YearEndClosure? closure) =>
        new(start, end, end.AddDays(1), 1, 1, [new(Guid.NewGuid(), "Compte", 0, 0, 0, 0, null, null)],
            new("0.00", "0.00", "0.00", "0.00", "0.00"), new string('A', 64), closure);

    private static YearEndTraceLine Line(Guid id, string action, DateTimeOffset at) =>
        new(id, action, "ExpensePayment", Guid.NewGuid(), new(2027, 1, 31), "Expense", Guid.NewGuid(), true,
            Guid.NewGuid(), true, null, "10.00", at);

    // E3 with a synthetic input, as in the audit: a line registered before closure and undone after it.
    [Fact]
    public void AnUndoAfterClosureAddsItsOwnRowAndLeavesTheRegistrationUnchanged()
    {
        var closure = new YearEndClosure("Acord", Guid.NewGuid(), new(2027, 2, 1, 0, 0, 0, TimeSpan.Zero));
        var review = Review(new(2027, 1, 1), new(2027, 1, 31), closure);
        var payment = Line(Guid.NewGuid(), "Registration", new(2027, 1, 31, 12, 0, 0, TimeSpan.Zero));
        var writer = new YearEndExportWriter();
        List<string[]> Trace(params YearEndTraceLine[] lines) =>
            CsvZip.Read(writer.Write(new("Comunitat", review, [], [], [], lines)))["traca.csv"].Skip(1).ToList();
        var before = Trace(payment);
        var after = Trace(payment, payment with { Action = "Reversal", RecordedAt = new(2027, 2, 2, 0, 0, 0, TimeSpan.Zero) });
        Assert.Equal(["Registre", "No"], before.Single().Where((_, i) => i is 1 or 14));
        Assert.Equal(before.Single(), after[0]);
        Assert.Equal([before[0][0], "Anul·lació", "2027-02-02T00:00:00Z", "Sí"], after[1].Where((_, i) => i is 0 or 1 or 13 or 14));
        Assert.DoesNotContain(CsvZip.Read(writer.Write(new("Comunitat", review, [], [], [], [payment])))["resum.csv"],
            r => r.Contains("Acord"));
    }

    // E6: the domain accepts calendar years 1979 and 2108; only the technical ZIP entry time is clamped.
    [Theory]
    [InlineData(1979, 1980, 1, 1)]
    [InlineData(2108, 2107, 12, 31)]
    [InlineData(2027, 2027, 12, 31)]
    public void ZipEntryTimesStayInRangeWhileTheCsvKeepsTheRealDates(int year, int entryYear, int entryMonth, int entryDay)
    {
        var review = Review(new(year, 1, 1), new(year, 12, 31), null);
        var export = new YearEndExport("Comunitat", review, [], [], [], []);
        var content = new YearEndExportWriter().Write(export);
        Assert.Equal(content, new YearEndExportWriter().Write(export));
        using var zip = new ZipArchive(new MemoryStream(content));
        Assert.All(zip.Entries, e => Assert.Equal(new DateTime(entryYear, entryMonth, entryDay), e.LastWriteTime.DateTime));
        var summary = CsvZip.Read(content)["resum.csv"];
        Assert.Equal(($"{year}-01-01", $"{year}-12-31"),
            (summary.Single(r => r[0] == "Inici")[1], summary.Single(r => r[0] == "Fi")[1]));
    }
}
