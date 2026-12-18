using System.Security.Cryptography;
using System.Text.Json;
using System.Data;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed partial class YearEndRepository(CommunityDbContext db, TimeProvider clock)
    : BaseRepository<Community>(db), IYearEndRepository, IYearEndExportReader
{
    private sealed record Period(DateOnly End, int Latest, int? Approved);

    private sealed record Stored(Guid RequestId, Guid Actor, string Agreement, DateTimeOffset RecordedAt, string Review)
    {
        public YearEndReview Snapshot() => JsonSerializer.Deserialize<YearEndReview>(Review)! with
        {
            Closure = new(Agreement, Actor, RecordedAt)
        };
    }

    private Task<Stored?> StoredAsync(Guid community, Guid actor, DateOnly start, CancellationToken ct) =>
        Context.Database.SqlQuery<Stored>($"""
            SELECT request_id AS "RequestId", actor AS "Actor", agreement AS "Agreement",
                recorded_at AS "RecordedAt", review::text AS "Review"
            FROM financial_year_closures WHERE community={community} AND start_date={start}
                AND comunitapp_can_administer(community,{actor})
            """).SingleOrDefaultAsync(ct);

    public async Task<YearEndReview?> ReviewAsync(Guid community, Guid actor, DateOnly start, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var stored = await StoredAsync(community, actor, start, ct);
        var result = stored?.Snapshot() ?? (await BuildAsync(community, actor, start, ct))?.Review;
        await tx.CommitAsync(ct);
        return result;
    }

    public async Task<Outcome<YearEndReview>> CloseAsync(Guid community, Guid actor, DateOnly start, CloseYear input, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        if (!await ReadOnlyQuery.AnyAsync(c => c.Id == community && Context.CanAdminister(community, actor), ct))
            return Outcome<YearEndReview>.Fail(Failure.NotFound);
        await FinancialPersistence.LockAsync(Context, community, ct);
        await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO financial_year_fences(community,revision) VALUES ({community},1)
            ON CONFLICT(community) DO UPDATE SET revision=financial_year_fences.revision+1
            """, ct);
        var stored = await StoredAsync(community, actor, start, ct);
        if (stored is not null)
        {
            var snapshot = stored.Snapshot();
            return stored.RequestId == input.RequestId && stored.Actor == actor &&
                stored.Agreement == input.Agreement && snapshot.Fingerprint == input.Fingerprint
                ? Outcome<YearEndReview>.Success(snapshot) : Outcome<YearEndReview>.Fail(Failure.Conflict);
        }
        var state = await BuildAsync(community, actor, start, ct);
        if (state is null) return Outcome<YearEndReview>.Fail(Failure.NotFound);
        var (review, ledger) = state.Value;
        if (!review.CanClose || review.Fingerprint != input.Fingerprint)
            return Outcome<YearEndReview>.Fail(Failure.Conflict);
        var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO financial_year_closures(community,start_date,end_date,version,request_id,fingerprint,
                agreement,actor,review,ledger)
            SELECT {community},{start},{review.End},{review.LatestVersion},{input.RequestId},{input.Fingerprint},
                {input.Agreement},{actor},{JsonSerializer.Serialize(review)}::jsonb,{ledger}::jsonb
            WHERE comunitapp_can_administer({community},{actor}) ON CONFLICT DO NOTHING
            """, ct);
        if (inserted != 1) return Outcome<YearEndReview>.Fail(Failure.Conflict);
        var saved = await StoredAsync(community, actor, start, ct);
        if (saved is null) return Outcome<YearEndReview>.Fail(Failure.NotFound);
        await tx.CommitAsync(ct);
        return Outcome<YearEndReview>.Success(saved.Snapshot());
    }

    private async Task<(YearEndReview Review, string Ledger)?> BuildAsync(Guid community, Guid actor, DateOnly start, CancellationToken ct)
    {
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
        var ledger = await YearEndLedger.ReadAsync(Context, community, start, period.End, ct);
        var totals = new YearEndTotals(ledger.Expenses, ledger.Payable, ledger.Issued, ledger.Receivable, ledger.PriorAdjustments, ledger.OtherIncome);
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { community, start, period, accounts, ledger })));
        return (new(start, period.End, today, period.Latest, period.Approved, accounts, totals, fingerprint, null), ledger.Details);
    }
}
