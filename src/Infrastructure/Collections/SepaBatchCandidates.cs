using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Banking;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Collections;

internal sealed record SepaBatchCandidate(Guid Id, Guid Property, string Kind, int Version, string PropertyName,
    string PayerName, DateOnly DueDate, decimal Amount, decimal IssuedAmount, string? Reference, int MandateCount,
    Guid? MandateId, string? MandateReference, string? IbanEnding, Guid? ReturnId, string? ReturnReason, Guid? ReservedBatch,
    Guid? Account = null, Guid? ProfileAccount = null, string? HolderName = null)
{
    // A receipt issued for one collection account can only be reconciled against that account.
    // The SEPA debtor is the holder accredited by the mandate, not the payer of the receipt.
    public string? Blocker => ReservedBatch is not null ? "reserved" : ReturnId is not null ? "returned"
        : Account is not null && ProfileAccount is not null && Account != ProfileAccount ? "account"
        : Amount > SepaCoreFileGenerator.MaximumDebit ? "amount"
        : MandateCount switch
        {
            0 => "missing",
            > 1 => "ambiguous",
            _ when HolderName is null => "holder",
            _ when SpanishSepaData.NormalizeText(HolderName, SpanishSepaData.PartyNameLength) is null => "payerName",
            _ when SepaConcept.Build(DueDate, Reference, PropertyName, Amount < IssuedAmount) is null => "concept",
            _ => null,
        };
}

/// <summary>
/// Shared candidate rules for SEPA batch previews and saves. Callers own the transaction,
/// so a save can lock the community and read candidates without nesting transactions.
/// </summary>
internal static class SepaBatchCandidates
{
    public const int Limit = 5000;

    public static async Task<Outcome<IReadOnlyList<SepaBatchCandidate>>> ReadAsync(CommunityDbContext db,
        TimeProvider clock, Guid community, Guid actor, SepaBatchQuery query, CancellationToken ct)
    {
        var zone = await db.Communities.Where(c => c.Id == community && db.CanAdminister(community, actor))
            .Select(c => c.TimeZoneId).SingleOrDefaultAsync(ct);
        if (zone is null) return Outcome<IReadOnlyList<SepaBatchCandidate>>.Fail(Failure.NotFound);

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
        if (query.CollectionDate < today)
            return Outcome<IReadOnlyList<SepaBatchCandidate>>.Invalid("collectionDate", "sepa.batch.collectionDate.invalid");

        // Match the ownership on the current receipt version, including payer corrections.
        // Partly paid receipts are collected for the remaining amount only.
        // Count only up to two mandates, since any ambiguity blocks the row.
        // A receipt in a saved batch stays blocked until that line is released.
        var candidates = await db.Database.SqlQuery<SepaBatchCandidate>($"""
            SELECT r.id AS "Id", r.property AS "Property", r.kind AS "Kind", r.version AS "Version",
                r.property_name AS "PropertyName", r.payer_name AS "PayerName",
                r.due_date AS "DueDate", r.remaining AS "Amount", r.amount AS "IssuedAmount", r.reference AS "Reference",
                mandates.count AS "MandateCount", mandates.id AS "MandateId",
                mandates.reference AS "MandateReference", mandates.ending AS "IbanEnding",
                returned.id AS "ReturnId", returned.reason AS "ReturnReason", reserved.batch AS "ReservedBatch",
                r.account AS "Account", profile."BankAccountId" AS "ProfileAccount", holder.name AS "HolderName"
            FROM receipt_balances r
            LEFT JOIN LATERAL (
                SELECT "BankAccountId" FROM "SepaCreditorProfiles"
                WHERE "CommunityId"=r.community ORDER BY "Version" DESC LIMIT 1
            ) profile ON true
            LEFT JOIN ordinary_receipt_state o ON r.kind='Ordinary'
                AND o.community=r.community AND o.property=r.property AND o.id=r.id
            LEFT JOIN assessment_receipts a ON r.kind='Assessment'
                AND a.community=r.community AND a.property=r.property AND a.id=r.id AND a.version=r.version
            JOIN "Ownerships" owner ON owner."CommunityId"=r.community AND owner."PropertyId"=r.property
                AND owner."Id"=COALESCE(o.ownership,a.ownership)
            CROSS JOIN LATERAL (
                SELECT count(*)::int AS count, (array_agg(m."Id"))[1] AS id,
                    min(m."Reference") AS reference, min(m."IbanEnding") AS ending
                FROM (
                    SELECT "Id", "Reference", "IbanEnding" FROM "SepaMandates"
                    WHERE "CommunityId"=r.community AND "PersonId"=owner."PersonId"
                        AND "CreditorIdentifier"={query.CreditorIdentifier} AND "RevokedAt" IS NULL
                        AND "SignedOn"<={today}
                    LIMIT 2
                ) m
            ) mandates
            LEFT JOIN sepa_mandate_current_holders holder ON mandates.count=1
                AND holder.community=r.community AND holder.mandate=mandates.id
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
            LEFT JOIN LATERAL (
                SELECT l.batch FROM sepa_batch_lines l
                WHERE l.community=r.community AND l.property=r.property AND l.released_at IS NULL
                    AND (r.kind='Ordinary' AND l.ordinary=r.id OR r.kind='Assessment' AND l.assessment=r.id)
            ) reserved ON true
            WHERE r.community={community} AND comunitapp_can_administer(r.community,{actor})
                AND r.remaining>0 AND r.due_date BETWEEN {query.From} AND {query.To}
            ORDER BY r.due_date, r.property_name, r.property, r.kind, r.id
            LIMIT {Limit + 1}
            """).ToListAsync(ct);

        return candidates.Count > Limit
            ? Outcome<IReadOnlyList<SepaBatchCandidate>>.Invalid("dates", "sepa.batch.tooMany")
            : Outcome<IReadOnlyList<SepaBatchCandidate>>.Success(candidates);
    }
}
