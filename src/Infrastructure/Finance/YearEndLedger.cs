using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

// Only payments and returns dated on or before year end affect that year's open items.
internal sealed record YearEndLedger(string Details, string Expenses, string Payable, string Issued, string Receivable, string PriorAdjustments, string OtherIncome)
{
    internal static Task<YearEndLedger> ReadAsync(CommunityDbContext db, Guid community, DateOnly start, DateOnly end, CancellationToken ct) =>
        db.Database.SqlQuery<YearEndLedger>($"""
            WITH expenses AS (
                SELECT e."Id" AS id,e."Date" AS date,e."CategoryId" AS category,c."Name" AS name,
                    e."Description" AS description,e."Origin" AS origin,e."Amount" AS amount,
                    CASE WHEN e."Amount"<0 THEN 0 ELSE e."Amount"-coalesce((
                        SELECT sum(p.amount) FROM active_expense_payments p
                        JOIN "StatementRows" s ON s."CommunityId"=p.community AND s."Id"=p.debit
                        WHERE p.community=e."CommunityId" AND p.expense=e."Id" AND s."Date"<={end}
                    ),0) END AS remaining
                FROM expense_report_entries e JOIN "ExpenseCategories" c ON c."CommunityId"=e."CommunityId" AND c."Id"=e."CategoryId"
                WHERE e."CommunityId"={community} AND e."Date" BETWEEN {start} AND {end}
            ), receipts AS (
                SELECT r.id,r.property,r.property_name,r.kind,r.version,r.due_date,r.amount,
                    r.amount-coalesce((
                        SELECT sum(p.amount) FROM payment_allocations p
                        JOIN "StatementRows" s ON s."CommunityId"=p.community AND s."Id"=p.source_row
                        WHERE p.community=r.community AND p.property=r.property AND s."Date"<={end}
                            AND ((r.kind='Ordinary' AND p.ordinary=r.id) OR (r.kind='Assessment' AND p.assessment=r.id))
                            AND NOT EXISTS (SELECT 1 FROM payment_reversals v WHERE v.community=p.community AND v.allocation=p.id)
                            AND NOT EXISTS (SELECT 1 FROM current_returns t
                                JOIN "StatementRows" d ON d."CommunityId"=t.community AND d."Id"=t.debit
                                WHERE t.community=p.community AND t.allocation=p.id AND d."Date"<={end})
                    ),0) AS remaining
                FROM issued_receipts r WHERE r.community={community} AND r.due_date BETWEEN {start} AND {end}
            )
            , incomes AS (
                SELECT id,source_row,received_on AS date,amount FROM active_other_incomes
                WHERE community={community} AND received_on BETWEEN {start} AND {end}
            )
            SELECT jsonb_build_object('otherIncomes',(SELECT coalesce(jsonb_agg(i ORDER BY i.date,i.id),'[]'::jsonb) FROM incomes i),
                'expenses',(SELECT jsonb_agg(e ORDER BY e.id,e.origin) FROM expenses e),
                'receipts',(SELECT jsonb_agg(r ORDER BY r.kind,r.property,r.id) FROM receipts r),
                'movements',(SELECT jsonb_agg(s."Id" ORDER BY s."Id") FROM "StatementRows" s
                    WHERE s."CommunityId"={community} AND s."Date" BETWEEN {start} AND {end} AND s."Status"<>'Ignored')
                )::text AS "Details",
                (SELECT (coalesce(sum(amount),0)+0.00)::text FROM expenses) AS "Expenses",
                (SELECT (coalesce(sum(amount),0)+0.00)::text FROM expenses WHERE origin='PriorAdjustment') AS "PriorAdjustments",
                (SELECT (coalesce(sum(remaining),0)+0.00)::text FROM expenses) AS "Payable",
                (SELECT (coalesce(sum(amount),0)+0.00)::text FROM receipts) AS "Issued",
                (SELECT (coalesce(sum(remaining),0)+0.00)::text FROM receipts) AS "Receivable",
                (SELECT (coalesce(sum(amount),0)+0.00)::text FROM incomes) AS "OtherIncome"
            """).SingleAsync(ct);
}
