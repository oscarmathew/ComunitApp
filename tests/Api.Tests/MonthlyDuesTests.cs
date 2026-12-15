using ComunitApp.Application.Finance;
using ComunitApp.Application.Allocation;
using ComunitApp.Application.Budgets;
using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Dues;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;
using ComunitApp.Domain.Ownerships;
using ComunitApp.Domain.People;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Finance;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class MonthlyDuesTests
{
    private sealed class AsOf(int day) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2027, 3, day, 0, 0, 0, TimeSpan.Zero);
    }

    private sealed class SignedIn(Guid id) : ICurrentAccount
    {
        public Guid? UserId => id;
        public bool IsAuthenticated => true;
        public Task<Account?> GetAsync(CancellationToken ct) => Task.FromResult<Account?>(new(id, false));
    }

    [PostgresFact]
    public async Task ConsolidationPreservesReviewedPayerAndReforecastsAfterApprovalWithoutDuplicatePeriods()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var community = Guid.NewGuid();
        var other = Guid.NewGuid();
        var admin = Guid.NewGuid();
        var member = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var home = new Property(community, Guid.NewGuid(), "1-1", PropertyKind.Residential);
        var category = new ExpenseCategory(community, Guid.NewGuid(), "Aigua", null);
        var bank = new BankAccount(community, Guid.NewGuid(), "Cobrament", admin, now);
        var reserve = new BankAccount(community, Guid.NewGuid(), "Reserva", admin, now);
        var seller = new Person(community, Guid.NewGuid(), "Sortint", null);
        var buyer = new Person(community, Guid.NewGuid(), "Entrant", null);
        var start = new DateOnly(2027, 1, 1);
        var old = new Ownership(community, Guid.NewGuid(), home.Id, seller.Id, start, admin, now);
        old.End(new(2027, 3, 14), admin, now);
        var next = new Ownership(community, Guid.NewGuid(), home.Id, buyer.Id, new(2027, 3, 15), admin, now);

        db.Users.AddRange(new ApplicationUser { Id = admin }, new ApplicationUser { Id = member });
        db.Communities.AddRange(new Community(community, "A", "UTC"), new Community(other, "B", "UTC"));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, admin, true),
            MembershipFixtures.Create(db, community, member), MembershipFixtures.Create(db, other, admin, true));
        db.Properties.Add(home);
        db.ExpenseCategories.Add(category);
        db.People.AddRange(seller, buyer);
        db.Ownerships.AddRange(old, next);
        db.BankAccounts.AddRange(bank, reserve);
        await db.SaveChangesAsync();

        MonthlyDuesService Service(CommunityDbContext context, Guid user)
        {
            var account = new SignedIn(user);
            return new(account, new MonthlyDuesRepository(context), new DuesSettingsRepository(context),
                Calculator(context, account), new ReceiptRepository(context), TimeProvider.System);
        }

        DuesPreviewService Calculator(CommunityDbContext context, ICurrentAccount account) =>
            new(account, new BudgetService(account, new CommunityAccessPolicy(new CommunityRepository(context), account), new BudgetRepository(context)),
                new AllocationRuleService(new AllocationRuleRepository(context), account, TimeProvider.System), new BankAccountRepository(context), TimeProvider.System);

        var rule = Guid.NewGuid();
        Assert.Equal(AllocationWriteStatus.Updated, await new AllocationRuleRepository(db).AppendAsAdministratorAsync(
            new(community, rule, Guid.NewGuid(), 1, "Totes", AllocationMethod.Equal, null, [home.Id], "Acord", admin, now),
            0, admin, default));
        var budgets = new BudgetRepository(db);
        var draft = new DraftBudget(new(2027, 12, 31), 0, "10.000000", [new(category.Id, "1200.00")]);
        await budgets.SaveAsync(community, start, draft, admin, default);
        await budgets.ApproveAsync(community, start, new(1, start, start, "Acta 1", null), admin, default);
        var input = new DuesPreviewInput(start, 2, new(2027, 1, 5), bank.Id, reserve.Id, [new(category.Id, rule)]);

        var dues = Service(db, admin);
        var proposal = new DraftDueInput(start, draft.ReserveRate, draft.Lines, input.Rules);
        var first = Assert.IsType<DraftDueImpact>((await dues.DraftImpactAsync(community, proposal, default)).Value);
        Assert.Equal(start, first.PeriodStart);
        Assert.Null(first.PreviousDate);
        Assert.Empty(first.PreviousTotals);
        Assert.Equal("110.00", first.Projection.Totals.Total);
        Assert.Equal(Failure.NotFound, (await Service(db, member).DraftImpactAsync(community, proposal, default)).Error);
        Assert.Equal(Failure.Invalid, (await dues.DraftImpactAsync(other, proposal, default)).Error);
        Assert.Equal(Failure.Invalid, (await dues.DraftImpactAsync(community, proposal with { Rules = [] }, default)).Error);
        Assert.Equal(Failure.Invalid, (await dues.DraftImpactAsync(community,
            proposal with { Lines = [new(category.Id, "1.003")] }, default)).Error);
        Assert.Empty((await dues.ListAsync(community, default)).Value!);
        var month = new DueMonthInput(start, 2, input.DueDate);
        Assert.Equal(Failure.Invalid, (await dues.ReviewAsync(community, month, default)).Error);
        Assert.Equal(Failure.NotFound, (await Service(db, member).ReviewAsync(community, month, default)).Error);

        var adminAccount = new SignedIn(admin);
        var settings = new DuesSettingsService(adminAccount,
            new BudgetService(adminAccount, new CommunityAccessPolicy(new CommunityRepository(db), adminAccount), budgets),
            Calculator(db, adminAccount), new DuesSettingsRepository(db));
        Assert.Equal(1, (await settings.SaveAsync(community, new(0, input), default)).Value);

        for (var index = 1; index <= 6; index++)
        {
            month = month with { DueDate = new(2027, index, 5) };
            var review = Assert.IsType<DueMonthReview>((await dues.ReviewAsync(community, month, default)).Value);
            Assert.Equal("110.00", review.Preview.Totals.Total);
            var confirmation = new ConfirmDueMonth(month, review.ReviewToken, []);
            if (index == 3)
            {
                Assert.Equal(new[] { old.Id, next.Id }, Assert.Single(review.Properties).Payers.Select(payer => payer.Id));
                Assert.Equal(Failure.Invalid, (await dues.ConfirmAsync(community, confirmation, default)).Error);
                Assert.Equal(Failure.Invalid, (await dues.ConfirmAsync(community,
                    confirmation with { Payers = [new(home.Id, Guid.NewGuid())] }, default)).Error);
                confirmation = confirmation with { Payers = [new(home.Id, next.Id)] };
            }
            Assert.Equal(Failure.Conflict, (await dues.ConfirmAsync(community,
                confirmation with { ReviewToken = new string('A', 64) }, default)).Error);

            async Task<Outcome<Guid>> Confirm()
            {
                await using var concurrent = fixture.Context();
                return await Service(concurrent, admin).ConfirmAsync(community, confirmation, default);
            }
            var attempts = index == 3 ? await Task.WhenAll(Confirm(), Confirm()) : [await Confirm()];
            var success = attempts.First(attempt => attempt.Error is null).Value;
            Assert.All(attempts, attempt => Assert.True(attempt.Error == Failure.Conflict || attempt.Value == success));
            Assert.Equal(success, (await dues.ConfirmAsync(community, confirmation, default)).Value);
            Assert.Equal(Failure.Conflict, (await dues.ReviewAsync(community, month with { DueDate = month.DueDate.AddDays(1) }, default)).Error);
            Assert.Equal(Failure.NotFound, (await Service(db, member).ReadAsync(community, success, default)).Error);
            Assert.Equal(Failure.NotFound, (await dues.ReadAsync(other, success, default)).Error);
            var detail = (await dues.ReadAsync(community, success, default)).Value!;
            Assert.Equal(index < 3 ? seller.Name : buyer.Name, Assert.Single(detail.Properties).PayerName);
        }

        var effective = new DateOnly(2027, 7, 1);
        var revisedDraft = proposal with { Lines = [new(category.Id, "1320.00")] };
        var impact = Assert.IsType<DraftDueImpact>((await dues.DraftImpactAsync(community, revisedDraft, default)).Value);
        Assert.Equal(effective, impact.PeriodStart);
        Assert.Equal(new DateOnly(2027, 6, 5), impact.PreviousDate);
        Assert.Equal("110.00", impact.PreviousTotals[home.Id]);
        Assert.Equal(new DueAmounts("120.00", "12.00", "132.00", "9.09"), impact.Projection.Totals);
        Assert.Equal(Failure.Invalid, (await dues.DraftImpactAsync(community,
            revisedDraft with { ReserveRate = null }, default)).Error);
        await budgets.SaveAsync(community, start, draft with { ExpectedVersion = 2, Lines = [new(category.Id, "1320.00")] }, admin, default);
        await budgets.ApproveAsync(community, start, new(3, effective, effective, "Acta 2", "Revisió"), admin, default);
        var revised = input with { BudgetVersion = 4, DueDate = effective.AddDays(4) };
        Assert.Equal(1, (await settings.SaveAsync(community, new(0, revised), default)).Value);

        var july = new DueMonthInput(start, 4, revised.DueDate);
        var adjusted = Assert.IsType<DueMonthReview>((await dues.ReviewAsync(community, july, default)).Value);
        Assert.Equal(new DueAmounts("120.00", "12.00", "132.00", "9.09"), adjusted.Preview.Totals);
        Assert.Null((await dues.ConfirmAsync(community, new(july, adjusted.ReviewToken, []), default)).Error);
        var history = (await dues.ListAsync(community, default)).Value!;
        Assert.Equal(7, history.Count);
        Assert.Equal(4, history[0].BudgetVersion);
        Assert.All(history.Skip(1), row => Assert.Equal(2, row.BudgetVersion));
        Assert.Equal("110.00", Assert.Single((await dues.ReadAsync(community, history[^1].Id, default)).Value!.Properties).Due.Amounts.Total);

        var saleMonth = history.Single(row => row.DueDate.Month == 3);
        Assert.Null(Assert.Single((await dues.ReadAsync(community, saleMonth.Id, default)).Value!.Properties).Receipt);
        Assert.Equal(Failure.NotFound, (await Service(db, member).IssueReceiptsAsync(community, saleMonth.Id, default)).Error);
        Assert.Equal(Failure.NotFound, (await dues.IssueReceiptsAsync(other, saleMonth.Id, default)).Error);
        async Task<Outcome<DueMonthDetails>> Issue()
        {
            await using var concurrent = fixture.Context();
            return await Service(concurrent, admin).IssueReceiptsAsync(community, saleMonth.Id, default);
        }
        var issues = await Task.WhenAll(Issue(), Issue());
        var issued = Assert.Single(issues.First(result => result.Error is null).Value!.Properties);
        var receipt = Assert.IsType<OrdinaryReceipt>(issued.Receipt);
        Assert.Equal("Entrant", issued.PayerName);
        Assert.Equal(new DueAmounts("100.00", "10.00", "110.00", "9.09"), issued.Due.Amounts);
        Assert.All(issues, outcome => Assert.True(outcome.Error == Failure.Conflict || Assert.Single(outcome.Value!.Properties).Receipt == receipt));
        Assert.Equal(receipt, Assert.Single((await dues.IssueReceiptsAsync(community, saleMonth.Id, default)).Value!.Properties).Receipt);
        Assert.Equal(receipt, Assert.Single((await dues.ReadAsync(community, saleMonth.Id, default)).Value!.Properties).Receipt);
        var collections = new CollectionRepository(db);
        var credit = await CollectionFixtures.ImportAsync(db, bank, "110.00");
        var wrongAmount = await CollectionFixtures.ImportAsync(db, bank, "109.99");
        var wrongAccount = await CollectionFixtures.ImportAsync(db, reserve, "110.00");
        var candidate = Assert.Single((await collections.CandidatesAsync(credit, admin, new(), default)).Value!.Items);
        Assert.Equal(receipt.Id, candidate.Id);
        Assert.Equal("Ordinary", candidate.Kind);
        Assert.Single((await collections.CandidatesAsync(wrongAmount, admin, new(), default)).Value!.Items);
        Assert.Empty((await collections.CandidatesAsync(wrongAccount, admin, new(), default)).Value!.Items);
        Assert.Equal(Failure.NotFound, (await collections.CandidatesAsync(credit, member, new(), default)).Error);
        Assert.Equal(Failure.NotFound, (await collections.CandidatesAsync(credit with { Community = other }, admin, new(), default)).Error);
        Assert.Equal(Failure.NotFound, (await collections.CandidatesAsync(credit with { Batch = wrongAmount.Batch }, admin, new(), default)).Error);
        var payment = new PaymentInput(Guid.NewGuid(), 0, [new(receipt.Id, home.Id, "Ordinary", 1, "100.01", "110.00")]);
        var changes = new OrdinaryChangeRepository(db, new ReceiptRepository(db));
        var manager = new OrdinaryChangeService(new SignedIn(admin), changes);
        Task<Outcome<int>> Change(OrdinaryChangeInput command) => manager.ChangeAsync(community, receipt.Id, command, default);
        var correct = new OrdinaryChangeInput(Guid.NewGuid(), 1, "Correct", old.Id, "Acord de compravenda");
        Assert.Null(await changes.ReadAsync(community, receipt.Id, member, default));
        Assert.Equal(Failure.NotFound, (await changes.ChangeAsync(other, receipt.Id, admin, correct, default)).Error);
        Assert.Equal(Failure.NotFound, (await changes.ChangeAsync(community, receipt.Id, member, correct, default)).Error);
        Assert.Equal(Failure.Invalid, (await Change(correct with { Reason = " " })).Error);
        Assert.Equal(Failure.Invalid, (await Change(correct with { OwnershipId = Guid.NewGuid() })).Error);
        Assert.Equal(Failure.Conflict, (await Change(correct with { OwnershipId = next.Id })).Error);
        Assert.Equal(2, (await Change(correct)).Value);
        Assert.Equal(2, (await Change(correct)).Value);
        Assert.Equal(Failure.Conflict, (await Change(correct with { Reason = "Altre" })).Error);
        var reviewed = (await manager.ReviewAsync(community, receipt.Id, default)).Value!;
        Assert.Equal("Sortint", reviewed.PayerName);
        Assert.Equal("110.00", reviewed.Amount);
        Assert.Equal(saleMonth.DueDate, reviewed.DueDate);
        var cancel = new OrdinaryChangeInput(Guid.NewGuid(), 2, "Cancel", null, "Emissió prematura");
        Assert.Equal(3, (await Change(cancel)).Value);
        var cancelled = Assert.Single((await dues.IssueReceiptsAsync(community, saleMonth.Id, default)).Value!.Properties);
        Assert.True(cancelled.Receipt!.Cancelled);
        Assert.Null(cancelled.Receipt.Remaining);
        Assert.Empty((await collections.CandidatesAsync(credit, admin, new(), default)).Value!.Items);
        Assert.Equal(Failure.Conflict, (await Change(correct with { RequestId = Guid.NewGuid(), Version = 3 })).Error);
        var reissue = new OrdinaryChangeInput(Guid.NewGuid(), 3, "Reissue", next.Id, "Confirmació");
        Assert.Equal(4, (await Change(reissue)).Value);
        Assert.Equal(3, (await Change(cancel)).Value);
        var audit = (await manager.ReviewAsync(community, receipt.Id, default)).Value!;
        Assert.Equal("Entrant", audit.PayerName);
        Assert.False(audit.Cancelled);
        Assert.Equal(new[] { "Reissue", "Cancel", "Correct", "Issue" }, audit.History.Select(change => change.Action));
        Assert.Equal(Failure.Conflict, (await collections.AllocateAsync(credit, admin, payment, default)).Error);
        payment = payment with { Lines = [payment.Lines[0] with { Version = 4 }] };
        var blocked = cancel with { Version = 4, RequestId = Guid.NewGuid() };
        Assert.Equal(Failure.NotFound, (await collections.AllocateAsync(credit, member, payment, default)).Error);
        Assert.Equal(Failure.NotFound, (await collections.AllocateAsync(credit with { Community = other }, admin, payment, default)).Error);
        Assert.Equal(Failure.Conflict, (await collections.AllocateAsync(wrongAccount, admin, payment, default)).Error);
        Assert.Null((await collections.AllocateAsync(credit, admin, payment, default)).Error);
        Assert.Null((await collections.AllocateAsync(credit, admin, payment, default)).Error);
        var statements = new StatementRepository(db);
        Assert.Equal("Partial", (await statements.RowAsync(community, credit.Batch, credit.Row, admin, default))!.Status);
        Assert.Equal(FinancialWriteStatus.Conflict, (await statements.ReviewAsync(community, credit.Batch, credit.Row,
            admin, new(1, "Ignore", null, null, false, null), now, default)).Status);
        Assert.Equal(Failure.Conflict, (await Change(blocked)).Error);
        Assert.Equal(Failure.Conflict, (await Change(correct with { Version = 4, RequestId = Guid.NewGuid() })).Error);
        var partial = (await collections.CandidatesAsync(credit, admin, new(), default)).Value!;
        var year = (await new YearEndRepository(db, new AsOf(6)).ReviewAsync(community, admin, start, default))!;
        Assert.Equal("110.00", year.Totals.Issued);
        Assert.Equal("9.99", year.Totals.Receivable);
        Assert.False(year.CanClose);
        Assert.Equal("9.99", partial.Available);
        Assert.Equal("9.99", Assert.Single(partial.Items).Remaining);
        var register = new ReceiptRegisterRepository(db, new AsOf(6));
        var ledger = new ReceiptRegisterService(new SignedIn(admin), register, new ReceiptRegisterCsv());
        var keyOfReceipt = new ReceiptKey(community, "Ordinary", home.Id, receipt.Id);
        var open = (await ledger.ReadAsync(community, new("1-1", "Ordinary", "partial"), default)).Value!;
        Assert.Equal("110.00", open.Issued);
        Assert.Equal("100.01", open.Paid);
        Assert.Equal("9.99", open.Remaining);
        Assert.Equal("9.99", open.Overdue);
        Assert.Equal("0.00", open.Returned);
        Assert.Equal("payment", Assert.Single((await ledger.HistoryAsync(keyOfReceipt, default)).Value!).Action);
        Assert.Null(await register.HistoryAsync(keyOfReceipt, member, default));
        Assert.Null(await register.HistoryAsync(keyOfReceipt with { Community = other }, admin, default));
        Assert.Null(await register.ReadAsync(community, member, new(), default));
        Assert.Equal(Failure.Invalid, (await ledger.ReadAsync(community, new(Status:"wrong"), default)).Error);
        Assert.Equal(Failure.Invalid, (await ledger.ReadAsync(community, new(From:open.AsOf, To:open.AsOf.AddDays(-1)), default)).Error);
        var due = Assert.Single(open.Items).DueDate;
        var export = await ledger.ExportAsync(community, new(From:due, To:due, Page:2), default);
        Assert.Contains("100,01", System.Text.Encoding.UTF8.GetString(export.Value!));
        Assert.Empty((await ledger.ReadAsync(community, new(From:due.AddDays(1)), default)).Value!.Items);
        var todayOnly = new BankReturnRepository(db, new AsOf(5));
        Assert.Empty((await todayOnly.OutstandingAsync(community, admin, new(), default)).Value!.Items);
        var tomorrow = new BankReturnRepository(db, new AsOf(6));
        var overdue = Assert.Single((await tomorrow.OutstandingAsync(community, admin, new(Search: "1-1"), default)).Value!.Items);
        var filtered = (await tomorrow.OutstandingAsync(community, admin, new(Page: 2, PageSize: 1, Search: "1-1"), default)).Value!;
        Assert.Empty(filtered.Items);
        Assert.Equal(1, filtered.Count);
        Assert.Equal("9.99", filtered.Total);
        var service = new BankReturnService(new SignedIn(admin), tomorrow, new OutstandingCsvWriter());
        var csv = await service.ExportOutstandingAsync(community, "1-1", default);
        Assert.Contains("\"9,99\";\"Sí\";\"No\"", System.Text.Encoding.UTF8.GetString(csv.Value!));
        Assert.True(overdue.Overdue);
        Assert.False(overdue.Returned);
        Assert.Equal("9.99", overdue.Remaining);
        var rest = new PaymentInput(Guid.NewGuid(), 0, [payment.Lines[0] with { Amount = "9.99", Remaining = "9.99" }]);
        Assert.Null((await collections.AllocateAsync(wrongAmount, admin, rest, default)).Error);
        Assert.Equal("0.00", Assert.Single((await dues.ReadAsync(community, saleMonth.Id, default)).Value!.Properties).Receipt!.Remaining);
        var link = Assert.Single(partial.History).Id;
        var returns = new BankReturnRepository(db, new AsOf(5));
        var debit = await CollectionFixtures.ImportAsync(db, bank, "-100.01", "Retorn");
        var key = new DebitKey(community, debit.Batch, debit.Row);
        var fee = await CollectionFixtures.ImportAsync(db, bank, "-3.50", "Comissió");
        var expense = await statements.ReviewAsync(community, fee.Batch, fee.Row, admin,
            new(1, "Create", category.Id, null, false, null), DateTimeOffset.UtcNow, default);
        var request = new ReturnInput(Guid.NewGuid(), link, "Rebut retornat", expense.Value!.ExpenseId, false);
        var reviewDebit = (await returns.ReviewAsync(key, admin, new(), default)).Value!;
        Assert.Equal(link, Assert.Single(reviewDebit.Options).Allocation);
        Assert.Equal("3.50", Assert.Single(reviewDebit.Fees).Amount);
        Assert.Equal(Failure.NotFound, (await returns.RegisterAsync(key, member, request, default)).Error);
        Assert.Equal(Failure.NotFound, (await returns.RegisterAsync(key with { Community = other }, admin, request, default)).Error);
        Assert.Equal(Failure.Conflict, (await returns.RegisterAsync(key, admin, request with { Fee = Guid.NewGuid() }, default)).Error);
        Assert.Equal(Failure.Conflict, (await returns.RegisterAsync(key, admin, request with { Allocation = Guid.NewGuid() }, default)).Error);
        Assert.Null((await returns.RegisterAsync(key, admin, request, default)).Error);
        Assert.Null((await returns.RegisterAsync(key, admin, request, default)).Error);
        Assert.Equal(Failure.Conflict, (await returns.RegisterAsync(key, admin, request with { RequestId = Guid.NewGuid() }, default)).Error);
        Assert.Equal("Returned", (await statements.RowAsync(community, debit.Batch, debit.Row, admin, default))!.Status);
        Assert.Equal(0, (await statements.GetAsync(community, debit.Batch, admin, default))!.PendingCount);
        Assert.Equal(FinancialWriteStatus.Conflict, (await statements.ReviewAsync(community, debit.Batch, debit.Row, admin,
            new(1, "Ignore", null, null, false, null), DateTimeOffset.UtcNow, default)).Status);
        Assert.Equal(Failure.Conflict, (await collections.ReverseAsync(credit, admin, link, "Error", default)).Error);
        Assert.Equal("9.99", (await collections.CandidatesAsync(credit, admin, new(), default)).Value!.Available);
        async Task<TreasuryAccount> Summary() =>
            (await new TreasuryRepository(db, new AsOf(5)).ListAsync(community, admin, new(), default))
                .Value!.Items.Single(item => item.Id == bank.Id);
        var dashboard = new FinanceDashboardRepository(db, new AsOf(5));
        var snapshot = Assert.IsType<FinanceDashboard>(await dashboard.ReadAsync(community, admin, default));
        Assert.Equal(2, snapshot.Budget!.Version);
        Assert.Equal("120.00", snapshot.Budget.Reserve);
        Assert.Equal(new DashboardDebt(1, "100.01"), snapshot.Receipts);
        Assert.Equal("110.00", Assert.Single(snapshot.Flows).Incoming);
        Assert.Equal("100.01", Assert.Single(snapshot.Flows).Outgoing);
        var totals = await Summary();
        Assert.Equal("110.00", totals.Collected);
        Assert.Equal("100.01", totals.Returned);
        Assert.Equal("9.99", totals.Net);
        var unpaid = Assert.Single((await returns.OutstandingAsync(community, admin, new(), default)).Value!.Items);
        var both = (await tomorrow.OutstandingAsync(community, admin, new(Search: "1-1"), default)).Value!;
        Assert.True(Assert.Single(both.Items).Overdue && both.Items[0].Returned);
        Assert.Equal("100.01", both.Total);
        var returnedReport = (await ledger.ReadAsync(community, new(Status:"returned"), default)).Value!;
        Assert.Equal("100.01", returnedReport.Returned);
        Assert.Equal("100.01", returnedReport.Remaining);
        Assert.Equal("100.01", returnedReport.Overdue);
        Assert.Contains((await ledger.HistoryAsync(keyOfReceipt, default)).Value!, e => e.Action == "return");
        Assert.True(unpaid.Returned);
        Assert.True((await manager.ReviewAsync(community, receipt.Id, default)).Value!.Blocked);
        Assert.Equal(Failure.Conflict, (await Change(blocked)).Error);
        Assert.False(unpaid.Overdue);
        var replacement = await CollectionFixtures.ImportAsync(db, bank, "100.01", "Nou cobrament");
        var replacementInput = new PaymentInput(Guid.NewGuid(), 0, [payment.Lines[0] with { Remaining = "100.01" }]);
        Assert.Null((await collections.AllocateAsync(replacement, admin, replacementInput, default)).Error);
        var settled = (await ledger.ReadAsync(community, new(Status:"paid"), default)).Value!;
        Assert.Equal("110.00", settled.Paid);
        Assert.Equal("0.00", settled.Returned);
        Assert.False(Assert.Single(settled.Items).Overdue);
        Assert.Empty((await returns.OutstandingAsync(community, admin, new(), default)).Value!.Items);
        Assert.Equal(Failure.Conflict, (await returns.CancelAsync(key, admin, request.RequestId, "Error", default)).Error);
        var replacementId = Assert.Single((await collections.CandidatesAsync(replacement, admin, new(), default)).Value!.History).Id;
        Assert.Null((await collections.ReverseAsync(replacement, admin, replacementId, "Correcció", default)).Error);
        Assert.Equal("100.01", unpaid.Remaining);
        Assert.Equal(Failure.NotFound, (await returns.OutstandingAsync(community, member, new(), default)).Error);
        Assert.Equal("3.50", Assert.Single((await returns.ReviewAsync(key, admin, new(), default)).Value!.History).FeeAmount);
        Assert.Equal(Failure.NotFound, (await returns.CancelAsync(key, member, request.RequestId, "Error", default)).Error);
        Assert.Null((await returns.CancelAsync(key, admin, request.RequestId, "Error", default)).Error);
        Assert.Null((await returns.CancelAsync(key, admin, request.RequestId, "Error", default)).Error);
        Assert.Empty((await returns.OutstandingAsync(community, admin, new(), default)).Value!.Items);
        Assert.Equal(1, await db.Expenses.CountAsync(e => e.CommunityId == community));

        Assert.Equal(Failure.NotFound, (await collections.ReverseAsync(credit, member, link, "Error", default)).Error);
        Assert.Null((await collections.ReverseAsync(credit, admin, link, "Error", default)).Error);
        Assert.Null((await collections.ReverseAsync(credit, admin, link, "Error", default)).Error);
        Assert.Equal("Error", Assert.Single((await collections.CandidatesAsync(credit, admin, new(), default)).Value!.History).Reason);
        var protectedReceipt = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM ordinary_receipts WHERE community={community} AND id={receipt.Id}"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, protectedReceipt.SqlState);

        var second = new Property(community, Guid.NewGuid(), "2-1", PropertyKind.Residential);
        db.Properties.Add(second);
        await db.SaveChangesAsync();
        var tinyRule = Guid.NewGuid();
        Assert.Equal(AllocationWriteStatus.Updated, await new AllocationRuleRepository(db).AppendAsAdministratorAsync(
            new(community, tinyRule, Guid.NewGuid(), 1, "Dues finques", AllocationMethod.Equal, null, [home.Id, second.Id], "Acord", admin, now),
            0, admin, default));
        var nextYear = new DateOnly(2028, 1, 1);
        await budgets.SaveAsync(community, nextYear, new(new(2028, 12, 31), 0, null, [new(category.Id, "0.01")]), admin, default);
        await budgets.ApproveAsync(community, nextYear, new(1, nextYear, nextYear, "Acta 3", null), admin, default);
        var tiny = new DuesPreviewInput(nextYear, 2, nextYear, bank.Id, null, [new(category.Id, tinyRule)]);
        Assert.Equal(1, (await settings.SaveAsync(community, new(0, tiny), default)).Value);

        async Task<Guid> Consolidate(DateOnly date)
        {
            var choice = new DueMonthInput(nextYear, 2, date);
            var proposed = (await dues.ReviewAsync(community, choice, default)).Value!;
            return (await dues.ConfirmAsync(community, new(choice, proposed.ReviewToken, []), default)).Value;
        }

        var tinyMonth = await Consolidate(nextYear);
        var tinyIssued = (await dues.IssueReceiptsAsync(community, tinyMonth, default)).Value!;
        Assert.Single(tinyIssued.Properties, row => row.Receipt is not null);
        Assert.Null(tinyIssued.Properties.Single(row => row.Due.PropertyId == second.Id).Receipt);
        var zero = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO ordinary_receipts (community,batch,property,actor) VALUES ({community},{tinyMonth},{second.Id},{admin})
            """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, zero.SqlState);

        var zeroMonth = await Consolidate(nextYear.AddMonths(1));
        Assert.Equal(Failure.Invalid, (await dues.IssueReceiptsAsync(community, zeroMonth, default)).Error);

        var immutable = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM monthly_dues_properties WHERE community={community}"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, immutable.SqlState);
    }
}
