using System.Data;
using ComunitApp.Application.Finance;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed partial class YearEndRepository
{
    // One repeatable-read snapshot keeps every file of the export consistent with the same review.
    public async Task<YearEndExport?> ExportAsync(Guid community, Guid actor, DateOnly start, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var stored = await StoredAsync(community, actor, start, ct);
        YearEndReview review;
        string ledger;
        if (stored is not null)
        {
            review = stored.Snapshot();
            ledger = await Context.Database.SqlQuery<string>($"""
                SELECT ledger::text AS "Value" FROM financial_year_closures
                WHERE community={community} AND start_date={start} AND comunitapp_can_administer(community,{actor})
                """).SingleAsync(ct);
        }
        else if (await BuildAsync(community, actor, start, ct) is { } live) (review, ledger) = live;
        else return null;

        // Standard export: the saved description, the agreement and the closer's name are not read (free text, people).
        var name = await ReadOnlyQuery.Where(c => c.Id == community).Select(c => c.Name).SingleAsync(ct);
        var expenses = await Context.Database.SqlQuery<YearEndExpenseLine>($"""
            SELECT x.id AS "Id", x.date AS "Date", x.name AS "Category",
                x.origin AS "Origin", (x.amount+0.00)::text AS "Amount", (x.remaining+0.00)::text AS "Remaining"
            FROM jsonb_to_recordset(coalesce(nullif({ledger}::jsonb->'expenses','null'::jsonb),'[]'::jsonb))
                AS x(id uuid,date date,name text,origin text,amount numeric,remaining numeric)
            ORDER BY x.date,x.id,x.origin
            """).ToListAsync(ct);
        var receipts = await Context.Database.SqlQuery<YearEndReceiptLine>($"""
            SELECT x.id AS "Id", x.kind AS "Kind", x.version AS "Version", x.property_name AS "Property",
                x.due_date AS "DueDate", (x.amount+0.00)::text AS "Amount", (x.remaining+0.00)::text AS "Remaining"
            FROM jsonb_to_recordset(coalesce(nullif({ledger}::jsonb->'receipts','null'::jsonb),'[]'::jsonb))
                AS x(id uuid,kind text,version integer,property_name text,due_date date,amount numeric,remaining numeric)
            ORDER BY x.due_date,x.property_name,x.kind,x.id
            """).ToListAsync(ct);
        var incomes = await Context.Database.SqlQuery<YearEndIncomeLine>($"""
            SELECT x.id AS "Id",x.source_row AS "Movement",x.date AS "Date",(x.amount+0.00)::text AS "Amount"
            FROM jsonb_to_recordset(coalesce(nullif({ledger}::jsonb->'otherIncomes','null'::jsonb),'[]'::jsonb))
                AS x(id uuid,source_row uuid,date date,amount numeric)
            ORDER BY x.date,x.id
            """).ToListAsync(ct);
        // Statement rows are immutable, so the saved IDs resolve to the same evidence after closure.
        var movements = await Context.Database.SqlQuery<YearEndMovementLine>($"""
            SELECT s."Id", b."AccountId" AS "Account", s."RowNumber", s."Date", s."ValueDate",
                CASE WHEN s."SignedAmount" ~ '^-?[0-9]+([.][0-9][0-9]?)?$' THEN (s."SignedAmount"::numeric+0.00)::text END AS "Amount",
                s."ErrorCodes"
            FROM jsonb_array_elements_text(coalesce(nullif({ledger}::jsonb->'movements','null'::jsonb),'[]'::jsonb)) m
            JOIN "StatementRows" s ON s."CommunityId"={community} AND s."Id"=m::uuid
            JOIN "StatementBatches" b ON b."CommunityId"=s."CommunityId" AND b."Id"=s."BatchId"
            WHERE comunitapp_can_administer({community},{actor})
            ORDER BY s."Date",b."AccountId",s."RowNumber",s."Id"
            """).ToListAsync(ct);
        // Links touching the year's movements or its saved lines, including undone ones and later events.
        // Registration and undo are separate rows with their own instant; reasons are free text and are not read.
        var trace = await Context.Database.SqlQuery<YearEndTraceLine>($"""
            WITH lines AS (
                SELECT (x->>'id')::uuid AS id FROM jsonb_array_elements(coalesce(nullif({ledger}::jsonb->'expenses','null'::jsonb),'[]'::jsonb)) x
                UNION SELECT (x->>'id')::uuid FROM jsonb_array_elements(coalesce(nullif({ledger}::jsonb->'receipts','null'::jsonb),'[]'::jsonb)) x
                UNION SELECT (x->>'id')::uuid FROM jsonb_array_elements(coalesce(nullif({ledger}::jsonb->'otherIncomes','null'::jsonb),'[]'::jsonb)) x
            ), events AS (
                SELECT p.id, 'ExpensePayment' AS kind, p.debit AS movement, 'Expense' AS target, p.expense AS target_id,
                    p.expense AS line, NULL::uuid AS origin, p.amount, p.recorded_at, v.recorded_at AS undone_at
                FROM expense_payments p LEFT JOIN expense_payment_reversals v ON v.community=p.community AND v.payment=p.id
                WHERE p.community={community}
                UNION ALL
                SELECT c.id, 'SupplierCredit', c.source_row, 'Expense', c.expense, c.id, NULL, c.amount, c.recorded_at, v.recorded_at
                FROM supplier_credits c LEFT JOIN supplier_credit_reversals v ON v.community=c.community AND v.credit=c.id
                WHERE c.community={community}
                UNION ALL
                SELECT p.id, 'ReceiptPayment', p.source_row, CASE WHEN p.ordinary IS NULL THEN 'Assessment' ELSE 'Ordinary' END,
                    coalesce(p.ordinary,p.assessment), coalesce(p.ordinary,p.assessment), NULL, p.amount, p.recorded_at, v.recorded_at
                FROM payment_allocations p LEFT JOIN payment_reversals v ON v.community=p.community AND v.allocation=p.id
                WHERE p.community={community}
                UNION ALL
                SELECT r.id, 'BankReturn', r.debit, CASE WHEN p.ordinary IS NULL THEN 'Assessment' ELSE 'Ordinary' END,
                    coalesce(p.ordinary,p.assessment), coalesce(p.ordinary,p.assessment), p.id, p.amount, r.recorded_at, r.cancelled_at
                FROM bank_returns r JOIN payment_allocations p ON p.community=r.community AND p.id=r.allocation
                WHERE r.community={community}
                UNION ALL
                SELECT c.id,'OtherIncome',c.source_row,'OtherIncome',c.id,c.id,NULL,c.amount,c.recorded_at,v.recorded_at
                FROM other_incomes c LEFT JOIN other_income_reversals v ON v.community=c.community AND v.income=c.id
                WHERE c.community={community}
            ), actions AS (
                SELECT e.*, 'Registration' AS action, e.recorded_at AS at FROM events e
                UNION ALL
                SELECT e.*, 'Reversal', e.undone_at FROM events e WHERE e.undone_at IS NOT NULL
            )
            SELECT a.id AS "Event", a.action AS "Action", a.kind AS "Kind", a.movement AS "Movement", s."Date" AS "BankDate",
                a.target AS "Target", a.target_id AS "TargetId", a.target_id IN (SELECT id FROM lines) AS "TargetIncluded",
                a.line AS "Line", a.line IN (SELECT id FROM lines) AS "LineIncluded", a.origin AS "Origin",
                (a.amount+0.00)::text AS "Amount", a.at AS "RecordedAt"
            FROM actions a JOIN "StatementRows" s ON s."CommunityId"={community} AND s."Id"=a.movement
            WHERE comunitapp_can_administer({community},{actor}) AND (s."Date" BETWEEN {start} AND {review.End}
                OR a.target_id IN (SELECT id FROM lines) OR a.line IN (SELECT id FROM lines))
            ORDER BY s."Date" NULLS LAST,a.at,a.kind,a.id,a.action
            """).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(name, review, expenses, receipts, movements, trace, incomes);
    }
}
