using System.Data;
using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Expenses;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Collections;

public sealed class SepaBatchPreviewRepository(CommunityDbContext db, TimeProvider clock) : ISepaBatchPreviewRepository
{
    private const int Limit = 5000;

    private sealed record Candidate(Guid Id, Guid Property, string Kind, string PropertyName, string PayerName,
        DateOnly DueDate, decimal Amount, decimal IssuedAmount, int MandateCount, string? MandateReference, string? IbanEnding,
        Guid? ReturnId, string? ReturnReason, string Total);

    public async Task<Outcome<SepaBatchPreview>> ReadAsync(
        Guid community, Guid actor, SepaBatchQuery query, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var zone = await db.Communities.Where(c => c.Id == community && db.CanAdminister(community, actor))
            .Select(c => c.TimeZoneId).SingleOrDefaultAsync(ct);
        if (zone is null) return Outcome<SepaBatchPreview>.Fail(Failure.NotFound);

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
        if (query.CollectionDate < today)
            return Outcome<SepaBatchPreview>.Invalid("collectionDate", "sepa.batch.collectionDate.invalid");

        // Match the ownership on the current receipt version, including payer corrections.
        // Partly paid receipts are collected for the remaining amount only.
        // Count only up to two mandates, since any ambiguity blocks the row.
        var candidates = await db.Database.SqlQuery<Candidate>($"""
            WITH candidates AS (
                SELECT r.id AS "Id", r.property AS "Property", r.kind AS "Kind",
                    r.property_name AS "PropertyName", r.payer_name AS "PayerName",
                    r.due_date AS "DueDate", r.remaining AS "Amount", r.amount AS "IssuedAmount",
                    mandates.count AS "MandateCount", mandates.reference AS "MandateReference", mandates.ending AS "IbanEnding",
                    returned.id AS "ReturnId", returned.reason AS "ReturnReason"
                FROM receipt_balances r
                LEFT JOIN ordinary_receipt_state o ON r.kind='Ordinary'
                    AND o.community=r.community AND o.property=r.property AND o.id=r.id
                LEFT JOIN assessment_receipts a ON r.kind='Assessment'
                    AND a.community=r.community AND a.property=r.property AND a.id=r.id AND a.version=r.version
                JOIN "Ownerships" owner ON owner."CommunityId"=r.community AND owner."PropertyId"=r.property
                    AND owner."Id"=COALESCE(o.ownership,a.ownership)
                CROSS JOIN LATERAL (
                    SELECT count(*)::int AS count, min(m."Reference") AS reference, min(m."IbanEnding") AS ending
                    FROM (
                        SELECT "Reference", "IbanEnding" FROM "SepaMandates"
                        WHERE "CommunityId"=r.community AND "PersonId"=owner."PersonId"
                            AND "CreditorIdentifier"={query.CreditorIdentifier} AND "RevokedAt" IS NULL
                            AND "SignedOn"<={today}
                        LIMIT 2
                    ) m
                ) mandates
                LEFT JOIN LATERAL (
                    SELECT t.id, t.reason FROM current_returns t
                    JOIN payment_allocations p ON p.community=t.community AND p.id=t.allocation
                    WHERE p.community=r.community AND p.property=r.property AND COALESCE(p.ordinary,p.assessment)=r.id
                        AND (p.ordinary IS NOT NULL)=(r.kind='Ordinary')
                        AND NOT EXISTS (SELECT 1 FROM return_recollections c
                            WHERE c.community=t.community AND c.bank_return=t.id)
                    ORDER BY t.recorded_at, t.id
                    LIMIT 1
                ) returned ON true
                WHERE r.community={community} AND comunitapp_can_administer(r.community,{actor})
                    AND r.remaining>0 AND r.due_date BETWEEN {query.From} AND {query.To}
                ORDER BY r.due_date, r.property_name, r.property, r.kind, r.id
                LIMIT {Limit + 1}
            )
            SELECT candidates.*,
                (COALESCE(SUM("Amount") FILTER (WHERE "MandateCount"=1 AND "ReturnId" IS NULL) OVER (),0))::text AS "Total"
            FROM candidates
            ORDER BY "DueDate", "PropertyName", "Property", "Kind", "Id"
            """).ToListAsync(ct);
        await tx.CommitAsync(ct);

        if (candidates.Count > Limit)
            return Outcome<SepaBatchPreview>.Invalid("dates", "sepa.batch.tooMany");

        var rows = candidates.Select(r => new SepaBatchRow(r.Id, r.Property, r.Kind, r.PropertyName, r.PayerName,
            r.DueDate, EuroMoney.Text(r.Amount), r.MandateCount == 1 ? r.MandateReference : null,
            r.MandateCount == 1 ? "•••• " + r.IbanEnding : null,
            r.ReturnId is not null ? "returned" : r.MandateCount switch { 0 => "missing", 1 => null, _ => "ambiguous" },
            r.ReturnId, r.ReturnReason,
            r.Amount < r.IssuedAmount ? EuroMoney.Text(r.IssuedAmount) : null)).ToArray();

        var readyCount = rows.Count(r => r.Blocker is null);
        return Outcome<SepaBatchPreview>.Success(new(rows, readyCount, rows.Length - readyCount,
            readyCount == 0 ? EuroMoney.Text(0) : candidates[0].Total));
    }
}
