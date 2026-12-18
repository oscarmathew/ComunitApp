using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Expenses;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Collections;

public sealed partial class SepaBatchRepository
{
    private async Task<Dictionary<Guid, SepaOrder>> OrdersAsync(Guid community, Guid batch, List<Line> lines, CancellationToken ct)
    {
        var history = (await db.Database.SqlQuery<SepaOrderEvent>($"""
            SELECT e.line AS "Line", e.version AS "Version", e.kind AS "Kind", e.allocation AS "Allocation",
                e.bank_return AS "BankReturn", e.evidence AS "Evidence", e.reason AS "Reason",
                e.actor AS "Actor", e.recorded_at AS "RecordedAt",
                (SELECT p."Name" FROM "CommunityMemberships" m
                    JOIN "People" p ON p."CommunityId"=m."CommunityId" AND p."Id"=m."PersonId"
                    WHERE m."CommunityId"=e.community AND m."UserId"=e.actor LIMIT 1) AS "ActorName"
            FROM sepa_order_events e JOIN sepa_batch_lines l ON l.community=e.community AND l.id=e.line
            WHERE l.community={community} AND l.batch={batch} ORDER BY e.version
            """).ToListAsync(ct)).ToLookup(e => e.Line);

        // Only exact allocations, never the gross amount of a grouped statement credit.
        var payments = (await db.Database.SqlQuery<SepaOrderPayment>($"""
            SELECT l.id AS "Line", p.id AS "Allocation", s."Date" AS "PaidOn", s."SignedAmount" AS "CreditAmount",
                p.source_row AS "SourceRow", t.id AS "BankReturn", t.reason AS "ReturnReason",
                p.amount::numeric(1000,2)::text AS "AllocatedAmount", s."RowNumber",
                left(COALESCE(NULLIF(btrim(s."Reference"),''),btrim(s."Description")),60) AS "BankReference"
            FROM sepa_batch_lines l
            JOIN sepa_batches b ON b.community=l.community AND b.id=l.batch
            JOIN "SepaCreditorProfiles" c ON c."CommunityId"=b.community AND c."Version"=b.profile_version
            JOIN active_payments p ON p.community=l.community AND p.property=l.property
                AND COALESCE(p.ordinary,p.assessment)=COALESCE(l.ordinary,l.assessment)
                AND (p.ordinary IS NOT NULL)=(l.ordinary IS NOT NULL)
                AND (p.ordinary IS NOT NULL OR p.assessment_version=l.receipt_version)
                AND p.amount=l.amount AND p.recorded_at>=b.created_at
            JOIN "StatementRows" s ON s."CommunityId"=p.community AND s."Id"=p.source_row
            JOIN "StatementBatches" sb ON sb."CommunityId"=s."CommunityId" AND sb."Id"=s."BatchId"
                AND sb."AccountId"=c."BankAccountId"
            LEFT JOIN current_returns t ON t.community=p.community AND t.allocation=p.id
            WHERE l.community={community} AND l.batch={batch} AND l.released_at IS NULL
                AND s."Date">=(SELECT min(e.bank_date) FROM sepa_batch_events e
                    WHERE e.community=l.community AND e.batch=l.batch)
            ORDER BY s."Date",p.id
            """).ToListAsync(ct)).ToLookup(p => p.Line);
        return lines.ToDictionary(l => l.LineId, l => new SepaOrder(l.LineId.ToString("N"),
            l.Remaining is decimal value ? EuroMoney.Text(value) : null,
            history[l.LineId].ToArray(), payments[l.LineId].ToArray()));
    }

    public async Task<Outcome<SepaBatchDetail>> RecordOrderAsync(Guid community, Guid actor, Guid batch,
        Guid line, SepaOrderInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(community, ct);
        var review = await DetailAsync(community, actor, batch, ct);
        if (review.Value is not { } detail) return review;
        var endToEndId = line.ToString("N");
        var item = detail.Items.SingleOrDefault(i => i.Order?.EndToEndId == endToEndId);
        if (item?.Order is not { } order) return Outcome<SepaBatchDetail>.Fail(Failure.NotFound);
        var last = order.History.LastOrDefault();
        if (last is not null && input.Version == last.Version - 1 && last.Actor == actor &&
            last.Kind == input.Kind && last.Allocation == input.Allocation && last.BankReturn == input.BankReturn &&
            last.Evidence == input.Evidence && last.Reason == input.Reason) return review;
        if (input.BatchVersion != detail.Version) return Outcome<SepaBatchDetail>.Fail(Failure.Conflict);

        var pending = last is null or { Kind: "Corrected" };
        var allowed = input.Kind switch
        {
            "Matched" => pending && detail.State == "Submitted" &&
                order.Payments.Any(p => p.Allocation == input.Allocation),
            "Returned" => last is { Kind: "Matched" } && order.Payments.Any(p =>
                p.Allocation == last.Allocation && p.BankReturn == input.BankReturn && p.BankReturn.HasValue),
            "Rejected" or "Cancelled" => pending,
            "Corrected" => !pending,
            _ => false
        };
        if (!input.Confirmed || !allowed || input.Version != (last?.Version ?? 0))
            return Outcome<SepaBatchDetail>.Fail(Failure.Conflict);

        if (input.Kind == "Corrected" && item.Released)
        {
            var reserved = await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS (SELECT FROM sepa_batch_lines l WHERE l.community={community}
                    AND l.property={item.Property} AND COALESCE(l.ordinary,l.assessment)={item.Id}
                    AND (l.ordinary IS NOT NULL)={item.Kind == "Ordinary"} AND l.released_at IS NULL) AS "Value"
                """).SingleAsync(ct);
            if (reserved) return Outcome<SepaBatchDetail>.Fail(Failure.Conflict);
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO sepa_order_events(community,line,version,kind,allocation,bank_return,evidence,reason,confirmed,actor)
            VALUES ({community},{line},{input.Version + 1},{input.Kind},{input.Allocation},{input.BankReturn},
                {input.Evidence},{input.Reason},{input.Confirmed},{actor})
            """, ct);

        if (input.Kind == "Returned")
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO return_recollections(community,bank_return,note,actor)
                VALUES ({community},{input.BankReturn},{input.Reason},{actor})
                ON CONFLICT (community,bank_return) DO NOTHING
                """, ct);

        if (item.Released || input.Kind is "Rejected" or "Cancelled" or "Returned")
        {
            var count = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE sepa_batch_lines l SET released_at=CASE WHEN e.kind='Corrected' THEN NULL ELSE e.recorded_at END
                FROM sepa_order_events e WHERE e.community=l.community AND e.line=l.id AND e.version={input.Version + 1}
                    AND l.community={community} AND l.batch={batch} AND l.id={line}
                """, ct);
            if (count != 1) return Outcome<SepaBatchDetail>.Fail(Failure.Conflict);
        }
        var saved = await DetailAsync(community, actor, batch, ct);
        if (saved.Error is null) await tx.CommitAsync(ct);
        return saved;
    }
}
