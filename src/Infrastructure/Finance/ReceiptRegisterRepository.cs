using System.Data;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed class ReceiptRegisterRepository(CommunityDbContext db, TimeProvider clock)
    : BaseRepository<Community>(db), IReceiptRegisterRepository
{
    private sealed record Balance(Guid Id, Guid Property, string Kind, string PropertyName, string PayerName,
        DateOnly DueDate, string? Reference, decimal Amount, decimal Remaining, bool Returned, bool Overdue);

    public Task<ReceiptRegister?> ReadAsync(Guid community, Guid actor, ReceiptQuery query, CancellationToken ct) =>
        ReadAsync(Context, clock, community, actor, query, false, ct);

    internal static async Task<ReceiptRegister?> ReadAsync(CommunityDbContext context, TimeProvider time, Guid community,
        Guid actor, ReceiptQuery filter, bool unpaidOnly, CancellationToken ct)
    {
        await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var zone = await context.Communities.Where(c => c.Id == community && context.CanAdminister(community, actor))
            .Select(c => c.TimeZoneId).SingleOrDefaultAsync(ct);
        if (zone is null) return null;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
        var query = context.Database.SqlQuery<Balance>($"""
            SELECT r.id AS "Id",r.property AS "Property",r.kind AS "Kind",r.property_name AS "PropertyName",
                r.payer_name AS "PayerName",r.due_date AS "DueDate",r.reference AS "Reference",r.amount AS "Amount",
                r.remaining AS "Remaining",r.remaining>0 AND r.due_date<{today} AS "Overdue",
                r.remaining>0 AND EXISTS(SELECT 1 FROM current_returns t JOIN payment_allocations p
                    ON p.community=t.community AND p.id=t.allocation
                    WHERE p.community=r.community AND p.property=r.property AND COALESCE(p.ordinary,p.assessment)=r.id
                    AND (p.ordinary IS NOT NULL)=(r.kind='Ordinary')) AS "Returned"
            FROM receipt_balances r WHERE r.community={community} AND comunitapp_can_administer({community},{actor})
            """).AsQueryable();
        if (unpaidOnly) query = query.Where(r => r.Returned || r.Overdue);
        if (filter.Search?.Trim() is { Length: > 0 } text)
        {
            var term = text.ToLowerInvariant();
            query = query.Where(r => r.PropertyName.ToLower().Contains(term) || r.PayerName.ToLower().Contains(term));
        }
        if (filter.Kind is not null) query = query.Where(r => r.Kind == filter.Kind);
        if (filter.From is DateOnly from) query = query.Where(r => r.DueDate >= from);
        if (filter.To is DateOnly to) query = query.Where(r => r.DueDate <= to);
        query = filter.Status switch
        {
            "paid" => query.Where(r => r.Remaining == 0),
            "pending" => query.Where(r => r.Remaining > 0),
            "partial" => query.Where(r => r.Remaining > 0 && r.Remaining < r.Amount),
            "overdue" => query.Where(r => r.Overdue),
            "returned" => query.Where(r => r.Returned),
            _ => query
        };
        var summary = await query.GroupBy(_ => 1).Select(g => new
        {
            Count = g.LongCount(), Issued = g.Sum(r => r.Amount).ToString(),
            Paid = g.Sum(r => r.Amount - r.Remaining).ToString(), Remaining = g.Sum(r => r.Remaining).ToString(),
            Overdue = g.Sum(r => r.Overdue ? r.Remaining : 0m).ToString(),
            Returned = g.Sum(r => r.Returned ? r.Remaining : 0m).ToString()
        }).SingleOrDefaultAsync(ct);
        var desc = filter.Descending;
        var ordered = filter.SortBy switch
        {
            "property" => desc ? query.OrderByDescending(r => r.PropertyName) : query.OrderBy(r => r.PropertyName),
            "amount" => desc ? query.OrderByDescending(r => r.Amount) : query.OrderBy(r => r.Amount),
            "remaining" => desc ? query.OrderByDescending(r => r.Remaining) : query.OrderBy(r => r.Remaining),
            _ => desc ? query.OrderByDescending(r => r.DueDate) : query.OrderBy(r => r.DueDate)
        };
        var offset = (filter.Page - 1) * filter.PageSize;
        var rows = await ordered.ThenBy(r => r.PropertyName).ThenBy(r => r.Property)
            .ThenBy(r => r.Kind).ThenBy(r => r.Id).Skip(offset).Take(filter.PageSize).ToListAsync(ct);
        await tx.CommitAsync(ct);
        var items = rows.Select(r => new OutstandingReceipt(r.Id, r.Property, r.Kind, r.PropertyName, r.PayerName,
            r.DueDate, r.Reference, EuroMoney.Text(r.Amount), EuroMoney.Text(r.Remaining), r.Returned, r.Overdue)).ToArray();
        var count = summary?.Count ?? 0;
        return new(items, filter.Page, filter.PageSize, count > offset + items.Length, count, Money(summary?.Issued),
            Money(summary?.Paid), Money(summary?.Remaining), Money(summary?.Overdue), Money(summary?.Returned), today);
    }

    // PostgreSQL sums can exceed decimal.MaxValue. Keep exact numeric text, including trailing cents.
    private static string Money(string? value) => value switch
    {
        null => "0.00",
        _ when !value.Contains('.') => value + ".00",
        _ when value[^2] == '.' => value + "0",
        _ => value
    };

    public async Task<IReadOnlyList<ReceiptEvent>?> HistoryAsync(ReceiptKey key, Guid actor, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await Context.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT 1 FROM issued_receipts WHERE community={key.Community} AND id={key.Id}
                AND property={key.Property} AND kind={key.Kind} AND comunitapp_can_administer(community,{actor})) AS "Value"
            """).SingleAsync(ct)) return null;
        var history = await Context.Database.SqlQuery<ReceiptEvent>($"""
            WITH payments AS (
                SELECT p.*,s."Date" AS paid_on FROM payment_allocations p
                JOIN "StatementRows" s ON s."CommunityId"=p.community AND s."Id"=p.source_row
                WHERE p.community={key.Community} AND p.property={key.Property} AND COALESCE(p.ordinary,p.assessment)={key.Id}
                  AND (p.ordinary IS NOT NULL)=({key.Kind}='Ordinary') AND comunitapp_can_administer(p.community,{actor})
            )
            SELECT p.paid_on AS "Date", 'payment' AS "Action",p.amount::numeric(28,2)::text AS "Amount",
                NULL::text AS "Reason", p.recorded_at AS "RecordedAt"
            FROM payments p
            UNION ALL
            SELECT p.paid_on,'reversal',p.amount::numeric(28,2)::text,v.reason,v.recorded_at
            FROM payments p JOIN payment_reversals v ON v.community=p.community AND v.allocation=p.id
            UNION ALL
            SELECT s."Date", 'return', p.amount::numeric(28,2)::text, t.reason, t.recorded_at
            FROM payments p JOIN bank_returns t ON t.community=p.community AND t.allocation=p.id
            JOIN "StatementRows" s ON s."CommunityId"=p.community AND s."Id"=t.debit
            UNION ALL
            SELECT s."Date", 'cancelReturn', p.amount::numeric(28,2)::text, t.cancellation, t.cancelled_at
            FROM payments p JOIN bank_returns t ON t.community=p.community AND t.allocation=p.id
            JOIN "StatementRows" s ON s."CommunityId"=p.community AND s."Id"=t.debit
            WHERE t.cancelled_at IS NOT NULL
            ORDER BY "RecordedAt" DESC
            """).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return history;
    }
}
