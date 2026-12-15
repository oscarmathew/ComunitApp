using System.Data;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed class ExpenseReportReader(CommunityDbContext db) : BaseRepository<Expense>(db), IExpenseReportReader
{
    private Task<bool> CanReadAsync(Guid community, Guid user, CancellationToken ct) => Context.Communities.AnyAsync(_ => Context.CanAdminister(community, user), ct);
    private IQueryable<Expense> Filter(Guid community, Guid user, ExpenseReportQuery query)
    {
        var rows = Context.Expenses.FromSqlRaw("SELECT * FROM expense_report_entries").AsNoTracking()
            .Where(e => e.CommunityId == community && Context.CanAdminister(community, user));
        if (query.CategoryId.HasValue) rows = rows.Where(e => e.CategoryId == query.CategoryId.Value && e.Origin != "PriorAdjustment");
        if (query.From.HasValue) rows = rows.Where(e => e.Date >= query.From.Value);
        if (query.To.HasValue) rows = rows.Where(e => e.Date <= query.To.Value);
        if (!string.IsNullOrWhiteSpace(query.Search)) rows = rows.Where(e => e.Description.Contains(query.Search));
        return rows;
    }
    private static IOrderedQueryable<Expense> Order(IQueryable<Expense> rows, ExpenseReportQuery query) => (query.SortBy switch
    {
        "description" => query.Descending ? rows.OrderByDescending(e => e.Description) : rows.OrderBy(e => e.Description),
        "amount" => query.Descending ? rows.OrderByDescending(e => e.Amount) : rows.OrderBy(e => e.Amount),
        _ => query.Descending ? rows.OrderByDescending(e => e.Date) : rows.OrderBy(e => e.Date),
    }).ThenBy(e => e.Id);
    private sealed record EntryBalance(Guid CommunityId, Guid Id, decimal Remaining, Guid? Original, bool IsCredit);

    private async Task<IReadOnlyList<ExpenseDetails>> DetailsAsync(IQueryable<Expense> rows, CancellationToken ct)
    {
        var balances = Context.Database.SqlQueryRaw<EntryBalance>("""
            SELECT community AS "CommunityId",expense AS "Id",remaining AS "Remaining",NULL::uuid AS "Original",false AS "IsCredit"
            FROM expense_balances UNION ALL SELECT community,id,0,expense,true FROM active_supplier_credits
            """);
        var details = await (from e in rows
            join b in balances on new { e.CommunityId, e.Id, IsCredit = e.Amount < 0 } equals new { b.CommunityId, b.Id, b.IsCredit }
            join c in Context.ExpenseCategories.AsNoTracking() on new { e.CommunityId, Id=e.CategoryId } equals new { c.CommunityId,c.Id }
            select new { Expense=e, Category=c.Name, b.Remaining, b.Original }).ToListAsync(ct);
        return details.Select(row => new ExpenseDetails(row.Expense.Id, row.Expense.CategoryId, row.Category, row.Expense.Date,
            row.Expense.Description, EuroMoney.Text(row.Expense.Amount), row.Expense.Currency, row.Expense.Origin,
            row.Expense.CreatedAt, EuroMoney.Text(row.Remaining), OriginalExpense: row.Original)).ToList();
    }

    public async Task<ExpenseReport?> ReadAsync(Guid community, Guid user, ExpenseReportQuery query, CancellationToken ct)
    {
        await using var transaction = await Context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var communityName = await Context.Communities.Where(c => c.Id == community && Context.CanAdminister(community, user))
            .Select(c => c.Name).SingleOrDefaultAsync(ct);
        if (communityName is null) return null;
        var rows = Filter(community, user, query);
        // Cast SUM(numeric) to text inside PostgreSQL: an aggregate can exceed .NET decimal.
        var totals = await rows.GroupBy(_ => 1).Select(group => new { Count = group.LongCount(), Total = group.Sum(e => e.Amount).ToString() }).SingleOrDefaultAsync(ct);
        var prior = await rows.Where(e => e.Origin == "PriorAdjustment").GroupBy(_ => 1)
            .Select(g => new { Count = g.LongCount(), Total = g.Sum(e => e.Amount).ToString() }).SingleOrDefaultAsync(ct);
        var categories = await (from row in rows.Where(e => e.Origin != "PriorAdjustment")
            join category in Context.ExpenseCategories.AsNoTracking()
                on new { row.CommunityId, Id = row.CategoryId } equals new { category.CommunityId, category.Id }
            group row by new { category.Id, category.Name } into categoryRows
            orderby categoryRows.Key.Name, categoryRows.Key.Id
            select new ExpenseCategoryTotal(categoryRows.Key.Id, categoryRows.Key.Name, categoryRows.LongCount(),
                categoryRows.Sum(e => e.Amount).ToString())).ToListAsync(ct);
        var details = await DetailsAsync(Order(rows, query).Skip(query.Paging.Offset).Take(query.Paging.Limit), ct);
        await transaction.CommitAsync(ct);
        return new(totals?.Count ?? 0, totals?.Total ?? "0.00", "EUR", PageWindow<ExpenseDetails>.From(details, query.Page, query.PageSize), communityName, categories, prior?.Total ?? "0.00", prior?.Count ?? 0);
    }
    public async Task<IReadOnlyList<ExpenseDetails>?> ReadExportAsync(Guid community, Guid user, ExpenseReportQuery query, int maximumRows, CancellationToken ct)
    {
        await using var transaction = await Context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await CanReadAsync(community, user, ct)) return null;
        var limit = Math.Clamp(maximumRows, 1, ExpenseReportService.MaximumExportRows);
        var result = await DetailsAsync(Order(Filter(community, user, query), query).Take(limit + 1), ct);
        await transaction.CommitAsync(ct);
        return result;
    }
}
