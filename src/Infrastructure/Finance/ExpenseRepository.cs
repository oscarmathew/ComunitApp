using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Expenses;
using Microsoft.EntityFrameworkCore;
using ComunitApp.Infrastructure.Services;
namespace ComunitApp.Infrastructure.Finance;

internal static class FinancialPersistence
{
    internal sealed record Debit(Guid Community, Guid Id, Guid Account, DateOnly Date, decimal Amount, bool Duplicate, Guid? LinkedExpense);

    internal static async Task<Debit?> DebitAsync(CommunityDbContext db, DebitKey key, Guid actor, CancellationToken ct)
    {
        var item = await (from s in db.StatementRows.AsNoTracking()
            join b in db.StatementBatches on new { s.CommunityId, Id = s.BatchId } equals new { b.CommunityId, b.Id }
            where s.CommunityId == key.Community && s.BatchId == key.Batch && s.Id == key.Row &&
                s.Status != "Ignored" && db.CanAdminister(key.Community, actor)
            select new { Row = s, b.AccountId, Duplicate = db.StatementRows.Any(o =>
                o.CommunityId == key.Community && o.Id != s.Id && o.Date == s.Date && o.Description == s.Description &&
                o.ErrorCodes == "" && o.Reference == s.Reference && o.SignedAmount == s.SignedAmount &&
                db.StatementBatches.Any(x => x.CommunityId == key.Community && x.Id == o.BatchId && x.AccountId == b.AccountId)) })
            .SingleOrDefaultAsync(ct);
        if (item is null || !item.Row.CanIncorporateExpense ||
            !EuroMoney.TryParse(item.Row.SignedAmount, out var signed, true)) return null;
        return new(key.Community, key.Row, item.AccountId, item.Row.Date!.Value, -signed, item.Duplicate, item.Row.ExpenseId);
    }

    internal static IQueryable<Guid> SettledDebits(CommunityDbContext db, Guid community, bool? complete = null) =>
        db.Database.SqlQuery<Guid>($"""
            SELECT debit AS "Value" FROM debit_totals WHERE community={community}
                AND ({complete}::boolean IS NULL OR complete={complete}::boolean)
            """);

    public static Task<int> LockAsync(CommunityDbContext db, Guid community, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({community.ToString()}))", ct);
    public static IQueryable<Expense> Expenses(CommunityDbContext db, Guid community, Guid user) =>
        db.Expenses.FromSqlRaw("SELECT * FROM current_expenses").AsNoTracking()
            .Where(e => e.CommunityId == community && db.CanAdminister(community, user));
    public static IQueryable<Expense> ClassifiedExpenses(CommunityDbContext db, Guid community, Guid user) =>
        db.Expenses.FromSqlRaw("SELECT * FROM classified_expenses").AsNoTracking()
            .Where(e => e.CommunityId == community && db.CanAdminister(community, user));
    public static IQueryable<Expense> AllExpenses(CommunityDbContext db, Guid community, Guid user) => db.Expenses.AsNoTracking().Where(e => e.CommunityId == community &&
        db.CanAdminister(community, user));
    public static Task<int> InsertExpenseAsync(CommunityDbContext db, Expense e, CancellationToken ct) => db.Database.ExecuteSqlInterpolatedAsync($"""
        INSERT INTO "Expenses" ("CommunityId", "Id", "CategoryId", "Date", "Description", "Amount", "Currency", "Origin", "CreatedByUserId", "CreatedAt")
        SELECT {e.CommunityId}, {e.Id}, {e.CategoryId}, {e.Date}, {e.Description}, {e.Amount}, {e.Currency}, {e.Origin}, {e.CreatedByUserId}, {e.CreatedAt}
        WHERE comunitapp_can_administer({e.CommunityId}, {e.CreatedByUserId})
        AND EXISTS (SELECT 1 FROM "ExpenseCategories" WHERE "CommunityId"={e.CommunityId} AND "Id"={e.CategoryId})
        ON CONFLICT ("CommunityId", "Id") DO NOTHING
        """, ct);
    private sealed record ExpenseBalance(Guid CommunityId, Guid Id, decimal Remaining);
    public static async Task<IReadOnlyList<ExpenseDetails>> DetailsAsync(CommunityDbContext db, IQueryable<Expense> query, CancellationToken ct)
    {
        var balances = db.Database.SqlQueryRaw<ExpenseBalance>("""
            SELECT community AS "CommunityId",expense AS "Id", remaining AS "Remaining" FROM expense_balances
            """);
        var rows = await (from e in query join balance in balances on new {e.CommunityId, e.Id} equals new {balance.CommunityId, balance.Id}
            join c in db.ExpenseCategories.AsNoTracking() on new {e.CommunityId, Id=e.CategoryId} equals new {c.CommunityId,c.Id}
            select new {Expense=e, CategoryName=c.Name, balance.Remaining}).ToListAsync(ct);
        return rows.Select(row => new ExpenseDetails(row.Expense.Id,row.Expense.CategoryId,row.CategoryName,row.Expense.Date,row.Expense.Description,
            EuroMoney.Text(row.Expense.Amount),row.Expense.Currency,row.Expense.Origin,row.Expense.CreatedAt, EuroMoney.Text(row.Remaining))).ToArray();
    }
}
public sealed class ExpenseRepository(CommunityDbContext db) : BaseRepository<Expense>(db), IExpenseRepository
{
    public async Task<IReadOnlyList<ExpenseDetails>> ListAsync(Guid community, Guid user, PageQuery page, CancellationToken ct)
    {
        var query = FinancialPersistence.Expenses(Context,community,user);
        if (!string.IsNullOrWhiteSpace(page.Search)) query=query.Where(e=>e.Description.Contains(page.Search));
        IOrderedQueryable<Expense> ordered = page.SortBy switch {
            "description" => page.Descending ? query.OrderByDescending(e=>e.Description) : query.OrderBy(e=>e.Description),
            "amount" => page.Descending ? query.OrderByDescending(e=>e.Amount) : query.OrderBy(e=>e.Amount),
            _ => page.Descending ? query.OrderByDescending(e=>e.Date) : query.OrderBy(e=>e.Date),
        };
        return await FinancialPersistence.DetailsAsync(Context,ordered.ThenBy(e=>e.Id).Skip(page.Offset).Take(page.Limit),ct);
    }
    public async Task<ExpenseDetails?> GetAsync(Guid community, Guid expense, Guid user, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var details = (await FinancialPersistence.DetailsAsync(Context,
            FinancialPersistence.ClassifiedExpenses(Context, community, user).Where(e => e.Id == expense), ct)).SingleOrDefault();
        if (details is null) return null;
        var history = await ExpensePaymentRepository.History(Context, community, user)
            .Where(p => p.Expense == expense).OrderByDescending(p => p.RecordedAt).ToListAsync(ct);
        var credits = await SupplierCreditRepository.History(Context, community, user)
            .Where(c => c.Expense == expense).OrderByDescending(c => c.Date).ThenBy(c => c.Id).ToListAsync(ct);
        var links = await (from row in Context.StatementRows.AsNoTracking()
            join batch in Context.StatementBatches on new { row.CommunityId, Id = row.BatchId } equals new { batch.CommunityId, batch.Id }
            join account in Context.BankAccounts on new { batch.CommunityId, Id = batch.AccountId } equals new { account.CommunityId, account.Id }
            where row.CommunityId == community && row.ExpenseId == expense && Context.CanAdminister(community, user)
            orderby row.Date descending, row.Id
            select new ExpenseStatementLink(row.BatchId, row.Id, row.Date, account.Name, row.RowNumber)).ToListAsync(ct);
        var changes = await ExpenseCorrectionRepository.History(Context, community, user)
            .Where(c => c.Original == expense || c.Replacement == expense).ToListAsync(ct);
        var correction = changes.SingleOrDefault(c => c.Original == expense && c.Revision == 0);
        var canCorrect = await ExpenseCorrectionRepository.Eligible(Context, community, user).AnyAsync(e => e.Id == expense, ct);
        return details with
        {
            StatementLinks = links, Payments = history, SupplierCredits = credits, Correction = correction, Remaining = correction is null ? details.Remaining : null,
            Previous = changes.SingleOrDefault(c => c.Replacement == expense),
            CanCorrect = canCorrect, CanClassify = !canCorrect && correction is null,
            Classifications = changes.Where(c => c.Revision > 0).OrderByDescending(c => c.Revision).ToArray()
        };
    }
    public async Task<FinancialWrite<ExpenseDetails>> CreateAsync(Expense expense, CancellationToken ct)
    {
        await using var tx=await Context.Database.BeginTransactionAsync(ct); await FinancialPersistence.LockAsync(Context,expense.CommunityId,ct);
        var query = FinancialPersistence.AllExpenses(Context, expense.CommunityId, expense.CreatedByUserId)
            .Where(e => e.Id == expense.Id);
        var old = await query.SingleOrDefaultAsync(ct);
        if (old is not null)
        {
            var same=old.CreatedByUserId==expense.CreatedByUserId&&old.Date==expense.Date&&old.Description==expense.Description&&old.Amount==expense.Amount&&old.CategoryId==expense.CategoryId&&old.Origin==expense.Origin;
            if (!same) return new(FinancialWriteStatus.Conflict);
        }
        else if (await FinancialPersistence.InsertExpenseAsync(Context, expense, ct) == 0)
            return new(FinancialWriteStatus.NotFound);
        var result = (await FinancialPersistence.DetailsAsync(Context, query, ct)).Single();
        await tx.CommitAsync(ct);
        return new(old is null ? FinancialWriteStatus.Written : FinancialWriteStatus.Existing, result);
    }
}
