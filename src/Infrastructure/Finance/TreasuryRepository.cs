using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Banking;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed class TreasuryRepository(CommunityDbContext db, TimeProvider clock) : BaseRepository<BankAccount>(db), ITreasuryRepository
{
    private sealed record Closing(int Revision, DateOnly Date, decimal Amount, Guid Actor);

    private async Task<DateOnly?> TodayAsync(Guid community, Guid actor, CancellationToken ct)
    {
        var zone = await Context.Communities.Where(c => c.Id == community && Context.CanAdminister(community, actor))
            .Select(c => c.TimeZoneId).SingleOrDefaultAsync(ct);
        return zone is null ? null : DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(),
            TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
    }

    public async Task<Outcome<int>> ConfirmAsync(Guid community, Guid account, Guid actor, DateOnly date, decimal amount,
        int expectedRevision, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(Context, community, ct);
        var today = await TodayAsync(community, actor, ct);
        if (today is null || !await ReadOnlyQuery.AnyAsync(a => a.CommunityId == community && a.Id == account &&
            Context.CanAdminister(community, actor), ct)) return Outcome<int>.Fail(Failure.NotFound);

        var last = await Context.Database.SqlQuery<Closing>($"""
            SELECT revision AS "Revision",closing_date AS "Date",amount AS "Amount",actor AS "Actor"
            FROM treasury_closings WHERE community={community} AND account={account}
                AND comunitapp_can_administer(community,{actor}) ORDER BY revision DESC LIMIT 1
            """).SingleOrDefaultAsync(ct);
        if (last is not null && last.Date == date && last.Amount == amount &&
            (last.Revision == expectedRevision || (last.Actor == actor && last.Revision == expectedRevision + 1)))
            return Outcome<int>.Success(last.Revision);
        if ((last?.Revision ?? 0) != expectedRevision) return Outcome<int>.Fail(Failure.Conflict);
        if (date > today || date < last?.Date) return Outcome<int>.Invalid("date", "treasury.date.invalid");

        var revision = expectedRevision + 1;
        var written = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO treasury_closings(community,account,revision,closing_date,amount,actor)
            SELECT {community},{account},{revision},{date},{amount},{actor}
            WHERE comunitapp_can_administer({community},{actor})
            """, ct);
        if (written != 1) return Outcome<int>.Fail(Failure.NotFound);
        await tx.CommitAsync(ct);
        return Outcome<int>.Success(revision);
    }

    public async Task<Outcome<PageWindow<TreasuryAccount>>> ListAsync(Guid community, Guid actor, PageQuery page, CancellationToken ct)
    {
        var today = await TodayAsync(community, actor, ct);
        if (today is null) return Outcome<PageWindow<TreasuryAccount>>.Fail(Failure.NotFound);
        var rows = await Context.Database.SqlQuery<TreasuryAccount>($"""
            WITH accounts AS (
                SELECT a."Id",a."Name",a."CommunityId"
                FROM "BankAccounts" a
                WHERE a."CommunityId"={community} AND comunitapp_can_administer(a."CommunityId",{actor})
                ORDER BY a."Name",a."Id" LIMIT {page.Limit} OFFSET {page.Offset}
            )
            SELECT a."Id",a."Name",m.imported AS "ImportedAt",m.last_date AS "LastMovement",
                (m.collected+0.00)::text AS "Collected",(m.paid+0.00)::text AS "Paid",(m.returned+0.00)::text AS "Returned",
                (m.collected-m.paid-m.returned+0.00)::text AS "Net",m.pending AS "Pending",m.errors AS "Errors",
                closing.closing_date AS "ClosingDate",(closing.amount+0.00)::text AS "Balance",
                coalesce(closing.revision,0) AS "Revision", (m.other_income+0.00)::text AS "OtherIncome"
            FROM accounts a
            LEFT JOIN LATERAL (
                SELECT closing_date,amount,revision FROM treasury_closings
                WHERE community=a."CommunityId" AND account=a."Id" ORDER BY revision DESC LIMIT 1
            ) closing ON true
            CROSS JOIN LATERAL (
                SELECT max(b."CreatedAt") AS imported,
                    max(s."Date") FILTER (WHERE s."ErrorCodes"='' AND s."Status"<>'Ignored' AND s."Date"<={today}) AS last_date,
                    coalesce(sum(c.paid) FILTER (WHERE s."Date"<={today} AND s."Date">coalesce(closing.closing_date,'-infinity'::date)),0) AS collected,
                    coalesce(sum((SELECT sum(i.amount) FROM active_other_incomes i WHERE i.community=s."CommunityId" AND i.source_row=s."Id"))
                        FILTER (WHERE s."Date"<={today} AND s."Date">coalesce(closing.closing_date,'-infinity'::date)),0) AS other_income,
                    coalesce(sum(d.paid) FILTER (WHERE s."Date"<={today} AND s."Date">coalesce(closing.closing_date,'-infinity'::date)),0) AS paid,
                    coalesce(sum(p.amount) FILTER (WHERE s."Date"<={today} AND s."Date">coalesce(closing.closing_date,'-infinity'::date)),0) AS returned,
                    count(*) FILTER (WHERE s."ErrorCodes"='' AND s."Status"<>'Ignored' AND s."Date"<={today}
                        AND NOT coalesce(c.complete,d.complete,false) AND r.debit IS NULL)::int AS pending,
                    count(*) FILTER (WHERE s."ErrorCodes"<>'' AND s."Status"<>'Ignored')::int AS errors
                FROM "StatementBatches" b
                JOIN "StatementRows" s ON s."CommunityId"=b."CommunityId" AND s."BatchId"=b."Id"
                LEFT JOIN credit_totals c ON c.community=s."CommunityId" AND c.source_row=s."Id"
                LEFT JOIN debit_totals d ON d.community=s."CommunityId" AND d.debit=s."Id"
                LEFT JOIN current_returns r ON r.community=s."CommunityId" AND r.debit=s."Id"
                LEFT JOIN payment_allocations p ON p.community=r.community AND p.id=r.allocation
                WHERE b."CommunityId"=a."CommunityId" AND b."AccountId"=a."Id"
            ) m ORDER BY a."Name",a."Id"
            """).ToListAsync(ct);
        return Outcome<PageWindow<TreasuryAccount>>.Success(PageWindow<TreasuryAccount>.From(rows, page.Page, page.PageSize));
    }
}
