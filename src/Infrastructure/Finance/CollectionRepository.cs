using System.Security.Cryptography;
using System.Text.Json;
using ComunitApp.Domain.Expenses;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Banking;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed class CollectionRepository(CommunityDbContext db) : BaseRepository<StatementImportRow>(db), ICollectionRepository
{
    private Task<StatementImportRow?> FindAsync(StatementCredit credit, Guid actor, CancellationToken ct) =>
        ReadOnlyQuery.SingleOrDefaultAsync(r => r.CommunityId == credit.Community && r.BatchId == credit.Batch &&
            r.Id == credit.Row && Context.CanAdminister(credit.Community, actor), ct);

    private IQueryable<ReceiptCandidate> Matching(StatementCredit credit, Guid actor) =>
        Context.Database.SqlQuery<ReceiptCandidate>($"""
            SELECT r.id AS "Id", r.property AS "PropertyId", r.kind AS "Kind", r.version AS "Version",
                r.property_name AS "PropertyName", r.payer_name AS "PayerName", r.due_date AS "DueDate",
                r.amount::text AS "Amount", r.reference AS "Reference", r.remaining::text AS "Remaining"
            FROM receipt_balances r JOIN "StatementBatches" b ON b."CommunityId"=r.community AND b."Id"={credit.Batch}
            WHERE r.community={credit.Community} AND comunitapp_can_administer({credit.Community},{actor})
                AND r.remaining>0 AND (r.account IS NULL OR r.account=b."AccountId")
            """);

    public async Task<Outcome<CreditReview>> CandidatesAsync(StatementCredit credit, Guid actor,
        PageQuery page, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var row = await FindAsync(credit, actor, ct);
        if (row is null) return Outcome<CreditReview>.Fail(Failure.NotFound);
        if (row.PendingCredit() is not decimal amount)
            return Outcome<CreditReview>.Fail(Failure.Conflict);
        var state = await StateAsync(credit, actor, amount, ct);
        var query = Matching(credit, actor);
        if (page.Search?.Trim() is { Length: > 0 } search)
        {
            var term = search.ToLowerInvariant();
            query = query.Where(r => r.PropertyName.ToLower().Contains(term) || r.PayerName.ToLower().Contains(term) ||
                (r.Reference != null && r.Reference.ToLower().Contains(term)));
        }
        var rows = await query.OrderByDescending(r => r.Remaining == EuroMoney.Text(state.Available)).ThenByDescending(r => r.DueDate).ThenBy(r => r.PropertyName)
            .ThenBy(r => r.Kind).ThenBy(r => r.PropertyId).ThenBy(r => r.Id)
            .Skip(page.Offset).Take(page.PageSize + 1).ToListAsync(ct);
        var history = await Context.Database.SqlQuery<PaymentHistory>($"""
            SELECT p.id AS "Id", r.property_name AS "PropertyName", COALESCE(a.payer_name,p.ordinary_payer,r.payer_name) AS "PayerName",
                r.due_date AS "DueDate", r.reference AS "Reference", p.amount::numeric(28,2)::text AS "Amount",
                p.recorded_at AS "RecordedAt", v.reason AS "Reason", v.recorded_at AS "ReversedAt", t.reason AS "ReturnReason"
            FROM payment_allocations p JOIN original_issued_receipts r ON r.community=p.community AND r.property=p.property
                AND r.id=COALESCE(p.ordinary,p.assessment) AND (r.kind='Ordinary')=(p.ordinary IS NOT NULL)
            LEFT JOIN assessment_receipts a ON a.community=p.community AND a.property=p.property
                AND a.id=p.assessment AND a.version=p.assessment_version
            LEFT JOIN payment_reversals v ON v.community=p.community AND v.allocation=p.id
            LEFT JOIN current_returns t ON t.community=p.community AND t.allocation=p.id
            WHERE p.community={credit.Community} AND p.source_row={credit.Row}
                AND comunitapp_can_administer({credit.Community},{actor})
            ORDER BY p.recorded_at DESC,p.id
            """).ToListAsync(ct);
        return Outcome<CreditReview>.Success(new(rows.Take(page.PageSize).ToArray(), page.Page, page.PageSize,
            rows.Count > page.PageSize, EuroMoney.Text(state.Available), state.Revision, history, state.Duplicate));
    }

    private sealed record State(decimal Available, int Revision, bool Duplicate);

    private Task<State> StateAsync(StatementCredit credit, Guid actor, decimal amount, CancellationToken ct) =>
        Context.Database.SqlQuery<State>($"""
            SELECT {amount} - COALESCE(t.paid,0) AS "Available",
                (SELECT (count(*)+count(v.allocation))::int FROM payment_allocations p
                    LEFT JOIN payment_reversals v ON v.community=p.community AND v.allocation=p.id
                    WHERE p.community=s."CommunityId" AND p.source_row=s."Id") AS "Revision",
                EXISTS(SELECT 1 FROM "StatementRows" o JOIN "StatementBatches" x
                    ON x."CommunityId"=o."CommunityId" AND x."Id"=o."BatchId"
                    WHERE o."CommunityId"=s."CommunityId" AND o."Id"<>s."Id" AND x."AccountId"=b."AccountId"
                    AND o."ErrorCodes"='' AND o."Date"=s."Date" AND o."SignedAmount"=s."SignedAmount"
                    AND o."Description"=s."Description" AND o."Reference" IS NOT DISTINCT FROM s."Reference") AS "Duplicate"
            FROM "StatementRows" s JOIN "StatementBatches" b ON b."CommunityId"=s."CommunityId" AND b."Id"=s."BatchId"
            LEFT JOIN credit_totals t ON t.community=s."CommunityId" AND t.source_row=s."Id"
            WHERE s."CommunityId"={credit.Community} AND s."Id"={credit.Row} AND b."Id"={credit.Batch}
                AND comunitapp_can_administer({credit.Community},{actor})
            """).SingleAsync(ct);

    public async Task<Outcome<Guid>> AllocateAsync(StatementCredit credit, Guid actor, PaymentInput input, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(Context, credit.Community, ct);
        var row = await FindAsync(credit, actor, ct);
        if (row is null) return Outcome<Guid>.Fail(Failure.NotFound);
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { credit, actor, input }));
        var previous = await Context.Database.SqlQuery<byte[]>($"""
            SELECT request_hash AS "Value" FROM payment_allocations
            WHERE community={credit.Community} AND request_id={input.RequestId} LIMIT 1
            """).SingleOrDefaultAsync(ct);
        if (previous is not null)
            return previous.SequenceEqual(hash) ? Outcome<Guid>.Success(input.RequestId) : Outcome<Guid>.Fail(Failure.Conflict);
        if (row.PendingCredit() is not decimal amount) return Outcome<Guid>.Fail(Failure.Conflict);
        var state = await StateAsync(credit, actor, amount, ct);
        if (state.Revision != input.Revision || (state.Duplicate && !input.AcknowledgeDuplicate))
            return Outcome<Guid>.Fail(Failure.Conflict);

        var ids = input.Lines.Select(l => l.Id).ToArray();
        var receipts = await Matching(credit, actor).Where(r => ids.Contains(r.Id))
            .ToDictionaryAsync(r => (r.Id, r.PropertyId, r.Kind), ct);
        var split = new List<(string, decimal)>();
        foreach (var line in input.Lines)
        {
            if (!receipts.Remove((line.Id, line.PropertyId, line.Kind), out var receipt) ||
                receipt.Version != line.Version || receipt.Remaining != line.Remaining ||
                !EuroMoney.TryParse(receipt.Remaining, out var remaining)) return Outcome<Guid>.Fail(Failure.Conflict);
            split.Add((line.Amount, remaining));
        }
        if (!PaymentSplit.Fits(state.Available, split)) return Outcome<Guid>.Fail(Failure.Conflict);

        var lines = JsonSerializer.Serialize(input.Lines);
        var count = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO payment_allocations(community,source_row,request_id,request_hash,property,ordinary,
                assessment,assessment_version,amount,actor,duplicate_acknowledged,ordinary_payer)
            SELECT {credit.Community},{credit.Row},{input.RequestId},{hash},r.property,
                CASE WHEN r.kind='Ordinary' THEN r.id END, CASE WHEN r.kind='Assessment' THEN r.id END,
                CASE WHEN r.kind='Assessment' THEN r.version END,l."Amount",{actor},{input.AcknowledgeDuplicate},
                CASE WHEN r.kind='Ordinary' THEN r.payer_name END
            FROM jsonb_to_recordset({lines}::jsonb) l("Id" uuid,"PropertyId" uuid,"Version" int,"Kind" text,"Amount" numeric)
            JOIN receipt_balances r ON r.community={credit.Community} AND r.property=l."PropertyId"
                AND r.id=l."Id" AND r.kind=l."Kind" AND r.version=l."Version" AND r.remaining>=l."Amount"
            WHERE comunitapp_can_administer({credit.Community},{actor})
            """, ct);
        if (count != input.Lines.Length) return Outcome<Guid>.Fail(Failure.Conflict);
        await tx.CommitAsync(ct);
        return Outcome<Guid>.Success(input.RequestId);
    }

    public async Task<Outcome<Guid>> ReverseAsync(StatementCredit credit, Guid actor, Guid allocation, string reason, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(Context, credit.Community, ct);
        if (await FindAsync(credit, actor, ct) is null) return Outcome<Guid>.Fail(Failure.NotFound);
        var count = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO payment_reversals(community,allocation,reason,actor)
            SELECT community,id,{reason},{actor} FROM payment_allocations
            WHERE community={credit.Community} AND source_row={credit.Row} AND id={allocation}
                AND comunitapp_can_administer({credit.Community},{actor})
                AND NOT EXISTS (SELECT 1 FROM current_returns WHERE community={credit.Community} AND allocation={allocation})
            ON CONFLICT DO NOTHING
            """, ct);
        if (count == 0)
        {
            var same = await Context.Database.SqlQuery<bool>($"""
                SELECT EXISTS(SELECT 1 FROM payment_reversals v JOIN payment_allocations p
                    ON p.community=v.community AND p.id=v.allocation
                    WHERE v.community={credit.Community} AND v.allocation={allocation} AND p.source_row={credit.Row}
                    AND v.actor={actor} AND v.reason={reason}) AS "Value"
                """).SingleAsync(ct);
            if (!same) return Outcome<Guid>.Fail(Failure.Conflict);
        }
        await tx.CommitAsync(ct);
        return Outcome<Guid>.Success(allocation);
    }
}
