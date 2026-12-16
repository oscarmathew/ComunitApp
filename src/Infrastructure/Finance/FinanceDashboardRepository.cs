using System.Data;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed class FinanceDashboardRepository(CommunityDbContext db, TimeProvider clock)
    : BaseRepository<Community>(db), IFinanceDashboardRepository
{
    public async Task<FinanceDashboard?> ReadAsync(Guid community, Guid actor, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var zone = await ReadOnlyQuery.Where(c => c.Id == community && Context.CanAdminister(community, actor))
            .Select(c => c.TimeZoneId).SingleOrDefaultAsync(ct);
        if (zone is null) return null;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
        var accounts = await Context.Database.SqlQuery<AccountClosing>($"""
            SELECT a."Name",t.closing_date AS "Date",t.amount::text AS "Amount"
            FROM "BankAccounts" a LEFT JOIN LATERAL (
                SELECT closing_date,amount FROM treasury_closings WHERE community=a."CommunityId" AND account=a."Id"
                ORDER BY revision DESC LIMIT 1
            ) t ON true
            WHERE a."CommunityId"={community} AND comunitapp_can_administer(a."CommunityId",{actor})
            ORDER BY a."Name",a."Id"
            """).ToListAsync(ct);
        var receipts = await Context.Database.SqlQuery<DashboardDebt>($"""
            SELECT count(*)::int AS "Count", coalesce(sum(r.remaining),0)::text AS "Amount"
            FROM receipt_balances r WHERE r.community={community} AND comunitapp_can_administer(r.community,{actor})
            AND r.remaining>0 AND (r.due_date<{today} OR EXISTS(
                SELECT 1 FROM current_returns t JOIN payment_allocations p ON p.community=t.community AND p.id=t.allocation
                WHERE p.community=r.community AND p.property=r.property AND coalesce(p.ordinary,p.assessment)=r.id
                AND (p.ordinary IS NOT NULL)=(r.kind='Ordinary')))
            """).SingleAsync(ct);
        var expenses = await Context.Database.SqlQuery<DashboardDebt>($"""
            SELECT count(*)::int AS "Count",coalesce(sum(remaining),0)::text AS "Amount"
            FROM expense_balances b JOIN current_expenses e ON e."CommunityId"=b.community AND e."Id"=b.expense
            WHERE b.community={community} AND comunitapp_can_administer(b.community,{actor})
            AND e."Date"<={today} AND remaining>0
            """).SingleAsync(ct);
        var flows = await FlowsAsync(community, actor, today, ct);
        var budget = await Context.Database.SqlQuery<DashboardBudget>($"""
            SELECT b.start_date AS "Start",b.end_date AS "End",b.version AS "Version",sum(l.amount)::text AS "Planned",
                round(sum(l.amount)*b.reserve_rate*0.01,2)::text AS "Reserve"
            FROM budget_entries b JOIN budget_lines l USING(community,start_date,version)
            WHERE b.community={community} AND comunitapp_can_administer(b.community,{actor}) AND b.approved
                AND b.effective_from<={today} AND b.end_date>={today}
            GROUP BY b.start_date,b.end_date,b.version,b.reserve_rate ORDER BY b.version DESC LIMIT 1
            """).SingleOrDefaultAsync(ct);
        var from = budget?.Start ?? new DateOnly(today.Year, 1, 1);
        var spending = await Context.Database.SqlQuery<ExpenseGroup>($"""
            SELECT c."Name",sum(e."Amount")::text AS "Amount"
            FROM expense_report_entries e JOIN "ExpenseCategories" c ON c."CommunityId"=e."CommunityId" AND c."Id"=e."CategoryId"
            WHERE e."CommunityId"={community} AND comunitapp_can_administer(e."CommunityId",{actor})
                AND e."Origin"<>'PriorAdjustment' AND e."Date" BETWEEN {from} AND {today}
            GROUP BY c."Id",c."Name" ORDER BY sum(e."Amount") DESC,c."Name",c."Id"
            """).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(today, accounts, receipts, expenses, flows, budget, from, spending);
    }

    private Task<List<MonthlyFlow>> FlowsAsync(Guid community, Guid actor, DateOnly today, CancellationToken ct)
    {
        var from = new DateOnly(today.Year, today.Month, 1).AddMonths(-11);
        return Context.Database.SqlQuery<MonthlyFlow>($"""
            SELECT date_trunc('month',s."Date"::timestamp)::date AS "Month",
                coalesce(sum(c.paid),0)::text AS "Incoming",
                (coalesce(sum(d.paid),0)+coalesce(sum(p.amount),0))::text AS "Outgoing",
                count(*) FILTER (WHERE NOT coalesce(c.complete,d.complete,false) AND r.debit IS NULL)::int AS "Pending"
            FROM "StatementRows" s
            LEFT JOIN credit_totals c ON c.community=s."CommunityId" AND c.source_row=s."Id"
            LEFT JOIN debit_totals d ON d.community=s."CommunityId" AND d.debit=s."Id"
            LEFT JOIN current_returns r ON r.community=s."CommunityId" AND r.debit=s."Id"
            LEFT JOIN payment_allocations p ON p.community=r.community AND p.id=r.allocation
            WHERE s."CommunityId"={community} AND comunitapp_can_administer(s."CommunityId",{actor})
                AND s."Date" BETWEEN {from} AND {today} AND s."Status"<>'Ignored' AND s."ErrorCodes"=''
            GROUP BY 1 ORDER BY 1
            """).ToListAsync(ct);
    }
}
