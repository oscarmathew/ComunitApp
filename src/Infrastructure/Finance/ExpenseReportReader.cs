using System.Data;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed class ExpenseReportReader(CommunityDbContext db) : BaseRepository<Expense>(db), IExpenseReportReader
{
    private Task<bool> CanReadAsync(Guid community, Guid user, CancellationToken ct) => Context.CommunityMemberships.AnyAsync(
        m => m.CommunityId == community && m.UserId == user && m.IsAdministrator, ct);
    private IQueryable<Expense> Filter(Guid community, Guid user, ExpenseReportQuery query)
    {
        var rows = FinancialPersistence.Expenses(Context, community, user);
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
    public async Task<ExpenseReport?> ReadAsync(Guid community, Guid user, ExpenseReportQuery query, CancellationToken ct)
    {
        await using var transaction = await Context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await CanReadAsync(community, user, ct)) return null;
        var rows = Filter(community, user, query);
        // Cast SUM(numeric) to text inside PostgreSQL: an aggregate can exceed .NET decimal.
        var totals = await rows.GroupBy(_ => 1).Select(group => new { Count = group.LongCount(), Total = group.Sum(e => e.Amount).ToString() }).SingleOrDefaultAsync(ct);
        var details = await FinancialPersistence.DetailsAsync(Context, Order(rows, query).Skip(query.Paging.Offset).Take(query.Paging.Limit), ct);
        await transaction.CommitAsync(ct);
        return new(totals?.Count ?? 0, totals?.Total ?? "0.00", "EUR", PageWindow<ExpenseDetails>.From(details, query.Page, query.PageSize));
    }
    public async Task<IReadOnlyList<ExpenseDetails>?> ReadExportAsync(Guid community, Guid user, ExpenseReportQuery query, int maximumRows, CancellationToken ct)
    {
        await using var transaction = await Context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await CanReadAsync(community, user, ct)) return null;
        var limit = Math.Clamp(maximumRows, 1, ExpenseReportService.MaximumExportRows);
        var result = await FinancialPersistence.DetailsAsync(Context, Order(Filter(community, user, query), query).Take(limit + 1), ct);
        await transaction.CommitAsync(ct);
        return result;
    }
}
