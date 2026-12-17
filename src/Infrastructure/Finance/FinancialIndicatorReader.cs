using ComunitApp.Application.Common;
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

    public async Task<DateOnly?> YearEndAsync(Guid community, Guid actor, DateOnly start, CancellationToken ct)
    {
        var ends = await db.BudgetEntries.AsNoTracking()
            .Where(b => b.Community == community && b.StartDate == start && db.CanAdminister(community, actor))
            .Select(b => b.EndDate).Distinct().Take(2).ToListAsync(ct);
        return ends.Count == 1 ? ends[0] : null;
    }

    public async Task<IReadOnlyList<IndicatorRow>?> RowsAsync(Guid community, Guid actor, Guid account, DateOnly start,
        DateOnly end, IndicatorRowKind kind, PageQuery page, CancellationToken ct)
    {
        if (!await db.BankAccounts.AsNoTracking()
                .AnyAsync(a => a.CommunityId == community && a.Id == account && db.CanAdminister(community, actor), ct))
            return null;
        var rows =
            from row in db.StatementRows.AsNoTracking()
            join batch in db.StatementBatches on new { row.CommunityId, Id = row.BatchId } equals new { batch.CommunityId, batch.Id }
            where row.CommunityId == community && batch.AccountId == account && row.Status != "Ignored" &&
                db.CanAdminister(community, actor)
            select new { Row = row, batch.CreatedAt };
        var valid = rows.Where(r => r.Row.ErrorCodes == "" && r.Row.Date >= start && r.Row.Date <= end);
        // Same criteria as the year review: settled credit or debit allocations, or a current bank return, are not pending.
        var filtered = kind switch
        {
            IndicatorRowKind.Pending => valid.Where(r =>
                !(db.CreditTotals.Where(c => c.Community == community && c.Row == r.Row.Id).Select(c => c.Complete).FirstOrDefault()
                    ?? db.DebitTotals.Where(d => d.Community == community && d.Row == r.Row.Id).Select(d => d.Complete).FirstOrDefault()
                    ?? false) &&
                !db.CurrentReturns.Any(x => x.Community == community && x.Debit == r.Row.Id)),
            IndicatorRowKind.Errors => rows.Where(r =>
                r.Row.Date == null || (r.Row.ErrorCodes != "" && r.Row.Date >= start && r.Row.Date <= end)),
            IndicatorRowKind.Duplicates => valid.Where(r => valid.Any(o => o.Row.Id != r.Row.Id &&
                o.Row.Date == r.Row.Date && o.Row.SignedAmount == r.Row.SignedAmount &&
                o.Row.Description == r.Row.Description && o.Row.Reference == r.Row.Reference)),
            _ => valid,
        };
        var ordered = kind == IndicatorRowKind.Duplicates
            ? filtered.OrderBy(r => r.Row.Date).ThenBy(r => r.Row.Description).ThenBy(r => r.Row.SignedAmount)
                .ThenBy(r => r.Row.Reference).ThenBy(r => r.CreatedAt).ThenBy(r => r.Row.RowNumber)
            : filtered.OrderBy(r => r.Row.Date == null).ThenBy(r => r.Row.Date).ThenBy(r => r.CreatedAt).ThenBy(r => r.Row.RowNumber);
        var items = await ordered.ThenBy(r => r.Row.Id).Skip(page.Offset).Take(page.Limit)
            .Select(r => new { r.Row.BatchId, r.Row.Id, r.Row.RowNumber, r.Row.Date, r.Row.SignedAmount, r.Row.Description, r.Row.Reference, r.Row.ErrorCodes })
            .ToListAsync(ct);
        return items.Select(r => new IndicatorRow(r.BatchId, r.Id, r.RowNumber, r.Date, r.SignedAmount, r.Description, r.Reference,
            r.ErrorCodes.Split(';', StringSplitOptions.RemoveEmptyEntries))).ToList();
    }
}
