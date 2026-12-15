using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed class SupplierCreditRepository(CommunityDbContext db)
    : BaseRepository<StatementImportRow>(db), ISupplierCreditRepository
{
    private Task<StatementImportRow?> FindAsync(StatementCredit key, Guid actor, CancellationToken ct) =>
        ReadOnlyQuery.SingleOrDefaultAsync(r => r.CommunityId == key.Community && r.BatchId == key.Batch &&
            r.Id == key.Row && Context.CanAdminister(key.Community, actor), ct);

    private IQueryable<CreditTarget> Options(Guid community, Guid actor, DateOnly date) =>
        Context.Database.SqlQuery<CreditTarget>($"""
            SELECT e."Id", e."Date",e."Description",c."Name" AS "Category",
                (e."Amount"-credits.total+0.00)::text AS "Available",
                EXISTS(SELECT 1 FROM budget_entries b WHERE b.community=e."CommunityId"
                    AND (b.start_date>e."Date" AND b.start_date<={date}
                         OR b.end_date>=e."Date" AND b.end_date<{date})) AS "PriorYear"
            FROM current_expenses e
            JOIN "ExpenseCategories" c ON c."CommunityId"=e."CommunityId" AND c."Id"=e."CategoryId"
            CROSS JOIN LATERAL (
                SELECT coalesce(sum(amount),0) AS total FROM active_supplier_credits
                WHERE community=e."CommunityId" AND expense=e."Id"
            ) credits
            WHERE e."CommunityId"={community} AND comunitapp_can_administer(e."CommunityId",{actor})
                AND e."Date"<={date} AND e."Amount">credits.total
                AND e."Amount"=(SELECT sum(p.amount) FROM active_expense_payments p
                    JOIN "StatementRows" s ON s."CommunityId"=p.community AND s."Id"=p.debit
                    WHERE p.community=e."CommunityId" AND p.expense=e."Id" AND s."Date"<={date})
            """);

    internal static IQueryable<SupplierCreditEntry> History(CommunityDbContext db, Guid community, Guid actor) =>
        db.Database.SqlQuery<SupplierCreditEntry>($"""
            SELECT c.id AS "Id",c.expense AS "Expense",s."BatchId" AS "Batch",s."Id" AS "Row",s."Date",e."Description",(c.amount+0.00)::text AS "Amount",
                c.prior_year AS "PriorYear",c.reason AS "Reason",c.recorded_at AS "RecordedAt",
                r.reason AS "Reversal",r.recorded_at AS "ReversedAt"
            FROM supplier_credits c JOIN "StatementRows" s ON s."CommunityId"=c.community AND s."Id"=c.source_row
            JOIN "Expenses" e ON e."CommunityId"=c.community AND e."Id"=c.expense
            LEFT JOIN supplier_credit_reversals r ON r.community=c.community AND r.credit=c.id
            WHERE c.community={community} AND comunitapp_can_administer(c.community,{actor})
            """);

    public async Task<Outcome<SupplierCreditReview>> ReviewAsync(StatementCredit key, Guid actor, PageQuery page, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var row = await FindAsync(key, actor, ct);
        if (row is null) return Outcome<SupplierCreditReview>.Fail(Failure.NotFound);
        if (row.PendingCredit() is not decimal amount) return Outcome<SupplierCreditReview>.Fail(Failure.Conflict);
        var state = await CreditState.ReadAsync(Context, key, actor, amount, ct);
        var options = Options(key.Community, actor, row.Date!.Value);
        if (page.Search?.Trim() is { Length: > 0 } search)
        {
            var term = search.ToLowerInvariant();
            options = options.Where(e => e.Description.ToLower().Contains(term) || e.Category.ToLower().Contains(term));
        }
        var rows = await options.OrderByDescending(e => e.Date).ThenBy(e => e.Id)
            .Skip(page.Offset).Take(page.PageSize + 1).ToListAsync(ct);
        var history = await History(Context, key.Community, actor).Where(c => c.Row == key.Row)
            .OrderByDescending(c => c.RecordedAt).ThenBy(c => c.Id).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return Outcome<SupplierCreditReview>.Success(new(EuroMoney.Text(state.Available), state.Revision,
            state.Duplicate, PageWindow<CreditTarget>.From(rows, page.Page, page.PageSize), history));
    }

    public async Task<Outcome<Guid>> RecordAsync(StatementCredit key, Guid actor, SupplierCreditInput input, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(Context, key.Community, ct);
        var row = await FindAsync(key, actor, ct);
        if (row is null) return Outcome<Guid>.Fail(Failure.NotFound);
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { key, actor, input }));
        var previous = await Context.Database.SqlQuery<byte[]>($"""
            SELECT request_hash AS "Value" FROM supplier_credits WHERE community={key.Community} AND id={input.RequestId}
            """).SingleOrDefaultAsync(ct);
        if (previous is not null)
            return previous.SequenceEqual(hash) ? Outcome<Guid>.Success(input.RequestId) : Outcome<Guid>.Fail(Failure.Conflict);
        if (row.PendingCredit() is not decimal amount) return Outcome<Guid>.Fail(Failure.Conflict);
        var state = await CreditState.ReadAsync(Context, key, actor, amount, ct);
        var target = await Options(key.Community, actor, row.Date!.Value).SingleOrDefaultAsync(e => e.Id == input.Expense, ct);
        if (target is null || state.Revision != input.Revision || state.Duplicate && !input.AcknowledgeDuplicate ||
            target.PriorYear != input.PriorYear || target.Available != input.Available ||
            !EuroMoney.TryParse(input.Amount, out var value) || !EuroMoney.TryParse(target.Available, out var limit) ||
            value > limit || value > state.Available) return Outcome<Guid>.Fail(Failure.Conflict);
        var count = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO supplier_credits(community,id,source_row,expense,amount,prior_year,reason,actor,request_hash,acknowledged)
            SELECT {key.Community},{input.RequestId},{key.Row},{target.Id},{value},{target.PriorYear},
                {input.Reason},{actor},{hash},{input.AcknowledgeDuplicate}
            WHERE comunitapp_can_administer({key.Community},{actor}) ON CONFLICT DO NOTHING
            """, ct);
        if (count != 1) return Outcome<Guid>.Fail(Failure.Conflict);
        await tx.CommitAsync(ct);
        return Outcome<Guid>.Success(input.RequestId);
    }

    public async Task<Outcome<Guid>> ReverseAsync(StatementCredit key, Guid actor, Guid id, string reason, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(Context, key.Community, ct);
        if (await FindAsync(key, actor, ct) is null) return Outcome<Guid>.Fail(Failure.NotFound);
        var count = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO supplier_credit_reversals(community,credit,reason,actor)
            SELECT community,id,{reason},{actor} FROM supplier_credits
            WHERE community={key.Community} AND source_row={key.Row} AND id={id}
                AND comunitapp_can_administer(community,{actor}) ON CONFLICT DO NOTHING
            """, ct);
        if (count == 0 && !await Context.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT 1 FROM supplier_credits c JOIN supplier_credit_reversals r
                ON c.community=r.community AND c.id=r.credit WHERE c.community={key.Community} AND c.source_row={key.Row}
                AND c.id={id} AND r.actor={actor} AND r.reason={reason}) AS "Value"
            """).SingleAsync(ct)) return Outcome<Guid>.Fail(Failure.Conflict);
        await tx.CommitAsync(ct);
        return Outcome<Guid>.Success(id);
    }
}
