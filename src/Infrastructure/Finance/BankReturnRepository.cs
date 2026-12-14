using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed class BankReturnRepository(CommunityDbContext db, TimeProvider clock)
    : BaseRepository<StatementImportRow>(db), IBankReturnRepository
{
    private async Task<FinancialPersistence.Debit?> FindAsync(DebitKey key, Guid actor, CancellationToken ct)
    {
        var debit = await FinancialPersistence.DebitAsync(Context, key, actor, ct);
        if (debit is null || debit.LinkedExpense.HasValue ||
            await FinancialPersistence.SettledDebits(Context, key.Community).ContainsAsync(key.Row, ct)) return null;
        return debit;
    }

    private IQueryable<ReturnOption> Options(FinancialPersistence.Debit d, Guid actor) => Context.Database.SqlQuery<ReturnOption>($"""
        SELECT p.id AS "Allocation",r.property_name AS "PropertyName",r.payer_name AS "PayerName",
            r.due_date AS "DueDate",r.reference AS "Reference",s."Date" AS "PaidOn",s."Description" AS "Description"
        FROM active_payments p JOIN issued_receipts r ON r.community=p.community AND r.property=p.property
            AND r.id=COALESCE(p.ordinary,p.assessment) AND (r.kind='Ordinary')=(p.ordinary IS NOT NULL)
        JOIN "StatementRows" s ON s."CommunityId"=p.community AND s."Id"=p.source_row
        JOIN "StatementBatches" b ON b."CommunityId"=p.community AND b."Id"=s."BatchId"
        WHERE p.community={d.Community} AND p.amount={d.Amount} AND b."AccountId"={d.Account}
            AND s."Date"<={d.Date} AND comunitapp_can_administer({d.Community},{actor})
            AND NOT EXISTS (SELECT 1 FROM current_returns t WHERE t.community=p.community AND t.allocation=p.id)
        """);

    private IQueryable<FeeOption> Fees(FinancialPersistence.Debit d, Guid actor) => Context.Database.SqlQuery<FeeOption>($"""
        SELECT e."Id", e."Description", e."Date", e."Amount"::text AS "Amount"
        FROM classified_expenses e WHERE e."CommunityId"={d.Community} AND comunitapp_can_administer({d.Community},{actor})
            AND EXISTS (SELECT 1 FROM "StatementRows" s JOIN "StatementBatches" b
                ON b."CommunityId"=s."CommunityId" AND b."Id"=s."BatchId"
                WHERE s."CommunityId"=e."CommunityId" AND s."ExpenseId"=e."Id" AND b."AccountId"={d.Account}
                AND s."Status" IN ('Linked','Created') AND s."SignedAmount"::numeric=-e."Amount")
            AND NOT EXISTS (SELECT 1 FROM current_returns t WHERE t.community=e."CommunityId" AND t.fee=e."Id")
        """);

    public async Task<Outcome<ReturnReview>> ReviewAsync(DebitKey key, Guid actor, PageQuery page, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var debit = await FindAsync(key, actor, ct);
        if (debit is null) return Outcome<ReturnReview>.Fail(Failure.NotFound);
        var history = await Context.Database.SqlQuery<ReturnEntry>($"""
            SELECT t.id AS "Id",r.property_name AS "PropertyName",COALESCE(a.payer_name,r.payer_name) AS "PayerName",
                r.due_date AS "DueDate",r.reference AS "Reference",s."Date" AS "PaidOn",t.reason AS "Reason",
                e."Description" AS "FeeDescription",e."Amount"::text AS "FeeAmount",t.cancellation AS "Cancellation"
            FROM bank_returns t JOIN payment_allocations p ON p.community=t.community AND p.id=t.allocation
            JOIN issued_receipts r ON r.community=p.community AND r.property=p.property
                AND r.id=COALESCE(p.ordinary,p.assessment) AND (r.kind='Ordinary')=(p.ordinary IS NOT NULL)
            LEFT JOIN assessment_receipts a ON a.community=p.community AND a.property=p.property
                AND a.id=p.assessment AND a.version=p.assessment_version
            JOIN "StatementRows" s ON s."CommunityId"=p.community AND s."Id"=p.source_row
            LEFT JOIN classified_expenses e ON e."CommunityId"=t.community AND e."Id"=t.fee
            WHERE t.community={key.Community} AND t.debit={key.Row} AND comunitapp_can_administer({key.Community},{actor})
            ORDER BY t.recorded_at DESC
            """).ToListAsync(ct);
        if (history.Any(h => h.Cancellation is null))
            return Outcome<ReturnReview>.Success(new([], [], history, debit.Duplicate, false, false));
        var options = await Options(debit, actor).OrderByDescending(o => o.PaidOn).ThenBy(o => o.Allocation)
            .Skip(page.Offset).Take(page.PageSize + 1).ToListAsync(ct);
        var fees = await Fees(debit, actor).OrderByDescending(f => f.Date).ThenBy(f => f.Id)
            .Skip(page.Offset).Take(page.PageSize + 1).ToListAsync(ct);
        return Outcome<ReturnReview>.Success(new(options.Take(page.PageSize).ToArray(), fees.Take(page.PageSize).ToArray(),
            history, debit.Duplicate, options.Count > page.PageSize, fees.Count > page.PageSize));
    }

    public async Task<Outcome<Guid>> RegisterAsync(DebitKey key, Guid actor, ReturnInput input, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(Context, key.Community, ct);
        var debit = await FindAsync(key, actor, ct);
        if (debit is null) return Outcome<Guid>.Fail(Failure.NotFound);
        var existing = await Context.Database.SqlQuery<bool>($"""
            SELECT (debit={key.Row} AND actor={actor} AND allocation={input.Allocation} AND reason={input.Reason}
                AND fee IS NOT DISTINCT FROM {input.Fee}::uuid AND acknowledged={input.AcknowledgeDuplicate}
                AND cancelled_at IS NULL) AS "Value" FROM bank_returns
            WHERE community={key.Community} AND id={input.RequestId}
            """).ToListAsync(ct);
        if (existing.Count > 0) return existing[0] ? Outcome<Guid>.Success(input.RequestId) : Outcome<Guid>.Fail(Failure.Conflict);
        if ((debit.Duplicate && !input.AcknowledgeDuplicate) ||
            !await Options(debit, actor).AnyAsync(o => o.Allocation == input.Allocation, ct) ||
            (input.Fee.HasValue && !await Fees(debit, actor).AnyAsync(f => f.Id == input.Fee, ct)))
            return Outcome<Guid>.Fail(Failure.Conflict);
        var count = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO bank_returns (community,id,debit,allocation,fee,reason,acknowledged,actor)
            SELECT {key.Community},{input.RequestId},{key.Row},{input.Allocation},{input.Fee},{input.Reason},
                {input.AcknowledgeDuplicate},{actor} WHERE comunitapp_can_administer({key.Community},{actor})
            ON CONFLICT DO NOTHING
            """, ct);
        if (count != 1) return Outcome<Guid>.Fail(Failure.Conflict);
        await tx.CommitAsync(ct);
        return Outcome<Guid>.Success(input.RequestId);
    }

    public async Task<Outcome<Guid>> CancelAsync(DebitKey key, Guid actor, Guid id, string reason, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(Context, key.Community, ct);
        if (await FindAsync(key, actor, ct) is null) return Outcome<Guid>.Fail(Failure.NotFound);
        var count = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE bank_returns t SET cancellation={reason},cancelled_at=clock_timestamp(),cancelled_by={actor}
            FROM active_payments p JOIN receipt_balances r ON r.community=p.community AND r.property=p.property
                AND r.id=COALESCE(p.ordinary,p.assessment) AND (r.kind='Ordinary')=(p.ordinary IS NOT NULL)
            WHERE t.community={key.Community} AND t.id={id} AND t.debit={key.Row} AND t.cancelled_at IS NULL
                AND t.community=p.community AND p.id=t.allocation AND r.remaining>=p.amount
                AND (p.ordinary IS NOT NULL OR p.assessment_version=r.version)
                AND comunitapp_can_administer({key.Community},{actor})
            """, ct);
        if (count == 0 && !await Context.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT 1 FROM bank_returns WHERE community={key.Community} AND debit={key.Row}
                AND id={id} AND cancellation={reason} AND cancelled_by={actor}) AS "Value"
            """).SingleAsync(ct)) return Outcome<Guid>.Fail(Failure.Conflict);
        await tx.CommitAsync(ct);
        return Outcome<Guid>.Success(id);
    }

    public async Task<Outcome<OutstandingReport>> OutstandingAsync(Guid community, Guid actor,
        PageQuery page, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var zone = await Context.Communities.Where(c => c.Id == community && Context.CanAdminister(community, actor))
            .Select(c => c.TimeZoneId).SingleOrDefaultAsync(ct);
        if (zone is null) return Outcome<OutstandingReport>.Fail(Failure.NotFound);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
        var query = Context.Database.SqlQuery<BalanceRow>($"""
            SELECT r.id AS "Id",r.property AS "Property",r.kind AS "Kind",r.property_name AS "PropertyName",
                r.payer_name AS "PayerName",r.due_date AS "DueDate",r.reference AS "Reference",r.amount AS "Amount",
                r.remaining AS "Remaining",r.due_date<{today} AS "Overdue",
                EXISTS(SELECT 1 FROM current_returns t JOIN payment_allocations p ON p.community=t.community AND p.id=t.allocation
                    WHERE p.community=r.community AND p.property=r.property AND COALESCE(p.ordinary,p.assessment)=r.id
                    AND (p.ordinary IS NOT NULL)=(r.kind='Ordinary')) AS "Returned"
            FROM receipt_balances r WHERE r.community={community} AND r.remaining>0 AND comunitapp_can_administer({community},{actor})
            """).Where(r => r.Returned || r.Overdue);
        if (page.Search?.Trim() is { Length: > 0 } text)
        {
            var term = text.ToLowerInvariant();
            query = query.Where(r => r.PropertyName.ToLower().Contains(term) || r.PayerName.ToLower().Contains(term));
        }
        var summary = await query.GroupBy(_ => 1)
            .Select(g => new { Count = g.LongCount(), Total = g.Sum(r => r.Remaining) }).SingleOrDefaultAsync(ct);
        var rows = await query.OrderBy(r => r.DueDate).ThenBy(r => r.PropertyName).ThenBy(r => r.Property)
            .ThenBy(r => r.Kind).ThenBy(r => r.Id).Skip(page.Offset).Take(page.PageSize).ToListAsync(ct);
        await tx.CommitAsync(ct);
        var items = rows.Select(r => new OutstandingReceipt(r.Id, r.Property, r.Kind, r.PropertyName, r.PayerName,
            r.DueDate, r.Reference, Euros(r.Amount), Euros(r.Remaining), r.Returned, r.Overdue)).ToArray();
        var count = summary?.Count ?? 0;
        return Outcome<OutstandingReport>.Success(new(items, page.Page, page.PageSize,
            count > page.Offset + items.Length, count, Euros(summary?.Total ?? 0), today));
    }

    private static string Euros(decimal amount) => amount.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

    private sealed record BalanceRow(Guid Id, Guid Property, string Kind, string PropertyName, string PayerName,
        DateOnly DueDate, string? Reference, decimal Amount, decimal Remaining, bool Returned, bool Overdue);
}
