using System.Security.Cryptography;
using System.Text.Json;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed class ExpensePaymentRepository(CommunityDbContext db)
    : BaseRepository<StatementImportRow>(db), IExpensePaymentRepository
{
    private sealed record State(decimal Paid, int Revision);

    private async Task<FinancialPersistence.Debit?> FindAsync(DebitKey key, Guid actor, CancellationToken ct)
    {
        var debit = await FinancialPersistence.DebitAsync(Context, key, actor, ct);
        if (debit is null || await Context.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT 1 FROM current_returns WHERE community={key.Community} AND debit={key.Row}) AS "Value"
            """).SingleAsync(ct)) return null;
        return debit;
    }

    private Task<State> StateAsync(DebitKey key, CancellationToken ct) =>
        Context.Database.SqlQuery<State>($"""
            SELECT COALESCE(SUM(p.amount) FILTER (WHERE v.payment IS NULL),0) AS "Paid",
                (count(*)+count(v.payment))::int AS "Revision"
            FROM expense_payments p LEFT JOIN expense_payment_reversals v
                ON v.community=p.community AND v.payment=p.id
            WHERE p.community={key.Community} AND p.debit={key.Row}
            """).SingleAsync(ct);

    internal static IQueryable<ExpensePaymentEntry> History(CommunityDbContext db, Guid community, Guid actor) =>
        db.Database.SqlQuery<ExpensePaymentEntry>($"""
            SELECT p.id AS "Id",p.expense AS "Expense",p.debit AS "Debit",s."BatchId" AS "Batch",e."Description",
                p.amount::numeric(28,2)::text AS "Amount",s."Date",a."Name" AS "Account",
                p.recorded_at AS "RecordedAt",v.reason AS "Reason",v.recorded_at AS "ReversedAt"
            FROM expense_payments p JOIN classified_expenses e ON e."CommunityId"=p.community AND e."Id"=p.expense
            JOIN "StatementRows" s ON s."CommunityId"=p.community AND s."Id"=p.debit
            JOIN "StatementBatches" b ON b."CommunityId"=p.community AND b."Id"=s."BatchId"
            JOIN "BankAccounts" a ON a."CommunityId"=p.community AND a."Id"=b."AccountId"
            LEFT JOIN expense_payment_reversals v ON v.community=p.community AND v.payment=p.id
            WHERE p.community={community} AND comunitapp_can_administer({community},{actor})
            """);

    private IQueryable<ExpenseOption> Options(FinancialPersistence.Debit debit, Guid actor) =>
        Context.Database.SqlQuery<ExpenseOption>($"""
            SELECT e."Id", e."Description", e."Date", c."Name" AS "Category", b.remaining::numeric(28,2)::text AS "Remaining"
            FROM current_expenses e JOIN expense_balances b ON b.community=e."CommunityId" AND b.expense=e."Id"
            JOIN "ExpenseCategories" c ON c."CommunityId"=b.community AND c."Id"=e."CategoryId"
            WHERE b.community={debit.Community} AND b.remaining>0 AND comunitapp_can_administer({debit.Community},{actor})
                AND ({debit.LinkedExpense}::uuid IS NULL OR e."Id"={debit.LinkedExpense}::uuid)
            """);

    public async Task<Outcome<ExpensePaymentReview>> ReadAsync(DebitKey key, Guid actor, PageQuery page, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var debit = await FindAsync(key, actor, ct);
        if (debit is null) return Outcome<ExpensePaymentReview>.Fail(Failure.NotFound);
        var state = await StateAsync(key, ct);
        var available = EuroMoney.Text(debit.Amount - state.Paid);
        var query = Options(debit, actor);
        if (page.Search?.Trim() is { Length: > 0 } search)
        {
            var term = search.ToLowerInvariant();
            query = query.Where(o => o.Description.ToLower().Contains(term) || o.Category.ToLower().Contains(term));
        }
        var rows = await query.OrderByDescending(o => o.Remaining == available).ThenByDescending(o => o.Date == debit.Date)
            .ThenByDescending(o => o.Date).ThenBy(o => o.Id).Skip(page.Offset).Take(page.PageSize + 1).ToListAsync(ct);
        var history = await History(Context, key.Community, actor).Where(p => p.Debit == key.Row)
            .OrderByDescending(p => p.RecordedAt).ToListAsync(ct);
        return Outcome<ExpensePaymentReview>.Success(new(available, state.Revision, debit.Duplicate, debit.LinkedExpense,
            PageWindow<ExpenseOption>.From(rows, page.Page, page.PageSize), history));
    }

    public async Task<Outcome<Guid>> PayAsync(DebitKey key, Guid actor, ExpensePaymentInput input, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(Context, key.Community, ct);
        var debit = await FindAsync(key, actor, ct);
        if (debit is null) return Outcome<Guid>.Fail(Failure.NotFound);
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { key, actor, input }));
        var previous = await Context.Database.SqlQuery<byte[]>($"""
            SELECT request_hash AS "Value" FROM expense_payments
            WHERE community={key.Community} AND request_id={input.RequestId} LIMIT 1
            """).SingleOrDefaultAsync(ct);
        if (previous is not null)
            return previous.SequenceEqual(hash) ? Outcome<Guid>.Success(input.RequestId) : Outcome<Guid>.Fail(Failure.Conflict);
        var state = await StateAsync(key, ct);
        if (state.Revision != input.Revision || (debit.Duplicate && !input.AcknowledgeDuplicate))
            return Outcome<Guid>.Fail(Failure.Conflict);
        var ids = input.Lines.Select(l => l.Expense).ToArray();
        var expenses = await Options(debit, actor).Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, ct);
        var split = new List<(string, decimal)>();
        foreach (var line in input.Lines)
        {
            if (!expenses.Remove(line.Expense, out var expense) || expense.Remaining != line.Remaining ||
                !EuroMoney.TryParse(expense.Remaining, out var remaining)) return Outcome<Guid>.Fail(Failure.Conflict);
            split.Add((line.Amount, remaining));
        }
        if (!PaymentSplit.Fits(debit.Amount - state.Paid, split)) return Outcome<Guid>.Fail(Failure.Conflict);
        var json = JsonSerializer.Serialize(input.Lines);
        var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO expense_payments(community,debit,expense,request_id,request_hash,amount,acknowledged,actor)
            SELECT {key.Community},{key.Row},b.expense,{input.RequestId},{hash},l."Amount",{input.AcknowledgeDuplicate},{actor}
            FROM jsonb_to_recordset({json}::jsonb) l("Expense" uuid,"Amount" numeric)
            JOIN expense_balances b ON b.community={key.Community} AND b.expense=l."Expense" AND b.remaining>=l."Amount"
            JOIN current_expenses e ON e."CommunityId"=b.community AND e."Id"=b.expense
            WHERE comunitapp_can_administer({key.Community},{actor})
            """, ct);
        if (inserted != input.Lines.Length) return Outcome<Guid>.Fail(Failure.Conflict);
        await tx.CommitAsync(ct);
        return Outcome<Guid>.Success(input.RequestId);
    }

    public async Task<Outcome<Guid>> ReverseAsync(DebitKey key, Guid actor, Guid payment, string reason, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(Context, key.Community, ct);
        if (await FindAsync(key, actor, ct) is null) return Outcome<Guid>.Fail(Failure.NotFound);
        var count = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO expense_payment_reversals(community,payment,reason,actor)
            SELECT community,id,{reason},{actor} FROM expense_payments
            WHERE community={key.Community} AND debit={key.Row} AND id={payment}
                AND NOT EXISTS (SELECT 1 FROM active_supplier_credits c WHERE c.community={key.Community} AND c.expense=expense_payments.expense)
                AND comunitapp_can_administer({key.Community},{actor})
            ON CONFLICT DO NOTHING
            """, ct);
        if (count == 0 && !await Context.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT 1 FROM expense_payment_reversals v JOIN expense_payments p
                ON p.community=v.community AND p.id=v.payment
                WHERE v.community={key.Community} AND v.payment={payment} AND p.debit={key.Row}
                AND v.actor={actor} AND v.reason={reason}) AS "Value"
            """).SingleAsync(ct)) return Outcome<Guid>.Fail(Failure.Conflict);
        await tx.CommitAsync(ct);
        return Outcome<Guid>.Success(payment);
    }
}
