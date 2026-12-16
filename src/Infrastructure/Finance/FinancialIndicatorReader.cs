using ComunitApp.Application.Finance;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed class FinancialIndicatorReader(CommunityDbContext db, TimeProvider clock) : IFinancialIndicatorReader
{
    public async Task<DateOnly?> CurrentYearAsync(Guid community, Guid actor, CancellationToken ct)
    {
        var zone = await db.Communities.AsNoTracking()
            .Where(c => c.Id == community && db.CanAdminister(community, actor))
            .Select(c => c.TimeZoneId).SingleOrDefaultAsync(ct);
        if (zone is null) return null;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(),
            TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
        var earliest = today.AddYears(-1).AddDays(1);
        var starts = db.BudgetEntries.AsNoTracking()
            .Where(b => b.Community == community && b.StartDate <= today)
            .Select(b => b.StartDate);
        return await starts.Where(s => s >= earliest).OrderByDescending(s => s).Select(s => (DateOnly?)s).FirstOrDefaultAsync(ct)
            ?? await starts.OrderByDescending(s => s).Select(s => (DateOnly?)s).FirstOrDefaultAsync(ct);
    }

    public async Task<IndicatorSources> ReadAsync(Guid community, Guid actor, DateOnly start, DateOnly end, CancellationToken ct)
    {
        var movements = await (
            from row in db.StatementRows.AsNoTracking()
            join batch in db.StatementBatches on new { row.CommunityId, Id = row.BatchId } equals new { batch.CommunityId, batch.Id }
            where row.CommunityId == community && row.ErrorCodes == "" && row.Status != "Ignored" &&
                row.Date >= start && row.Date <= end && db.CanAdminister(community, actor)
            orderby row.Date, batch.CreatedAt, row.RowNumber
            select new IndicatorMovement(batch.AccountId, row.Date!.Value, row.SignedAmount, row.Description, row.Reference))
            .ToListAsync(ct);
        var imports = await db.StatementBatches.AsNoTracking()
            .Where(b => b.CommunityId == community && db.CanAdminister(community, actor))
            .GroupBy(b => b.AccountId)
            .Select(g => new { Account = g.Key, Last = g.Max(b => b.CreatedAt) })
            .ToDictionaryAsync(i => i.Account, i => i.Last, ct);
        var previous = start.AddDays(-1);
        var closings = await db.TreasuryClosings.AsNoTracking()
            .Where(c => c.Community == community && c.ClosingDate == previous && db.CanAdminister(community, actor))
            .Select(c => new { c.Account, c.Revision, c.Amount })
            .ToListAsync(ct);
        var opening = closings.GroupBy(c => c.Account)
            .ToDictionary(g => g.Key, g => g.MaxBy(c => c.Revision)!.Amount);
        return new(movements, imports, opening);
    }
}
