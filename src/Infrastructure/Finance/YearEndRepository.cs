using System.Data;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed class YearEndRepository(CommunityDbContext db, TimeProvider clock)
    : BaseRepository<Community>(db), IYearEndRepository
{
    private sealed record Period(DateOnly End, int Latest, int? Approved);

    public async Task<YearEndReview?> ReviewAsync(Guid community, Guid actor, DateOnly start, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var zone = await ReadOnlyQuery.Where(c => c.Id == community && Context.CanAdminister(community, actor))
            .Select(c => c.TimeZoneId).SingleOrDefaultAsync(ct);
        if (zone is null) return null;
        var period = await Context.Database.SqlQuery<Period>($"""
            SELECT end_date AS "End", max(version) AS "Latest", max(version) FILTER (WHERE approved) AS "Approved"
            FROM budget_entries WHERE community={community} AND start_date={start}
                AND comunitapp_can_administer(community,{actor}) GROUP BY end_date
            """).SingleOrDefaultAsync(ct);
        if (period is null) return null;

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
        var accounts = await Context.Database.SqlQuery<YearEndAccount>($"""
            SELECT a."Id", a."Name", m.movements AS "Movements", m.pending AS "Pending",
                m.errors AS "Errors", m.undated AS "UndatedErrors",
                (closing.amount+0.00)::text AS "ConfirmedBalance", closing.revision AS "BalanceRevision"
            FROM "BankAccounts" a
            LEFT JOIN LATERAL (
                SELECT amount,revision FROM treasury_closings
                WHERE community=a."CommunityId" AND account=a."Id" AND closing_date={period.End}
                ORDER BY revision DESC LIMIT 1
            ) closing ON true
            CROSS JOIN LATERAL (
                SELECT count(*) FILTER (WHERE s."ErrorCodes"='' AND s."Date" IS NOT NULL)::int AS movements,
                    count(*) FILTER (WHERE s."ErrorCodes"='' AND s."Date" IS NOT NULL
                        AND NOT coalesce(c.complete,d.complete,false) AND r.debit IS NULL)::int AS pending,
                    count(*) FILTER (WHERE s."ErrorCodes"<>'' AND s."Date" IS NOT NULL)::int AS errors,
                    count(*) FILTER (WHERE s."Date" IS NULL)::int AS undated
                FROM "StatementBatches" b
                JOIN "StatementRows" s ON s."CommunityId"=b."CommunityId" AND s."BatchId"=b."Id"
                LEFT JOIN credit_totals c ON c.community=s."CommunityId" AND c.source_row=s."Id"
                LEFT JOIN debit_totals d ON d.community=s."CommunityId" AND d.debit=s."Id"
                LEFT JOIN current_returns r ON r.community=s."CommunityId" AND r.debit=s."Id"
                WHERE b."CommunityId"=a."CommunityId" AND b."AccountId"=a."Id" AND s."Status"<>'Ignored'
                    AND (s."Date" BETWEEN {start} AND {period.End} OR s."Date" IS NULL)
            ) m
            WHERE a."CommunityId"={community} AND comunitapp_can_administer(a."CommunityId",{actor})
            ORDER BY a."Name",a."Id"
            """).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(start, period.End, today, period.Latest, period.Approved, accounts);
    }
}
