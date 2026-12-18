using ComunitApp.Application.Finance;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

internal sealed record CreditState(decimal Available, int Revision, bool Duplicate)
{

    internal static Task<CreditState> ReadAsync(CommunityDbContext db, StatementCredit credit, Guid actor, decimal amount, CancellationToken ct) =>
        db.Database.SqlQuery<CreditState>($"""
            SELECT {amount} - COALESCE(t.paid,0) AS "Available",
                (SELECT (count(*)+count(v.allocation))::int FROM payment_allocations p
                    LEFT JOIN payment_reversals v ON v.community=p.community AND v.allocation=p.id
                    WHERE p.community=s."CommunityId" AND p.source_row=s."Id") +
                (SELECT (count(*)+count(v.credit))::int FROM supplier_credits p
                    LEFT JOIN supplier_credit_reversals v ON v.community=p.community AND v.credit=p.id
                    WHERE p.community=s."CommunityId" AND p.source_row=s."Id") +
                (SELECT (count(*)+count(v.income))::int FROM other_incomes p
                    LEFT JOIN other_income_reversals v ON v.community=p.community AND v.income=p.id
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
}
