using System.Data;
using ComunitApp.Application.Common;
using ComunitApp.Application.Coefficients;
using ComunitApp.Domain.Coefficients;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Services;

public sealed class CoefficientReviewReader(CommunityDbContext db) : BaseRepository<PropertyCoefficientRevision>(db), ICoefficientReviewReader
{
    public async Task<CoefficientReviewSnapshot?> ReadAsAdministratorAsync(Guid communityId, Guid userId, PageQuery page,
        bool pendingOnly, CancellationToken cancellationToken)
    {
        await using var transaction = await Context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        if (!await Context.CommunityMemberships.AnyAsync(member => member.CommunityId == communityId && member.UserId == userId && member.IsAdministrator, cancellationToken)) return null;
        var policy = await Context.CoefficientPolicyRevisions.AsNoTracking().Where(item => item.CommunityId == communityId)
            .OrderByDescending(item => item.Version).FirstOrDefaultAsync(cancellationToken);
        var policyId = policy?.Id ?? Guid.Empty;
        // PostgreSQL numeric SUM stays exact; materialize text, never a rounded CLR decimal sum.
        var totals = await Context.Database.SqlQuery<ReviewTotals>($"""
            SELECT count(p."Id") AS "PropertyCount", count(p."Id") FILTER (WHERE v."Id" IS NULL) AS "PendingCount",
                COALESCE(sum(v."Value"), 0)::text AS "Total"
            FROM "Properties" p
            LEFT JOIN LATERAL (
                SELECT c."Id", c."Value" FROM "PropertyCoefficientRevisions" c
                WHERE c."CommunityId" = p."CommunityId" AND c."PropertyId" = p."Id" AND c."PolicyRevisionId" = {policyId}
                ORDER BY c."Version" DESC LIMIT 1
            ) v ON true
            WHERE p."CommunityId" = {communityId}
                AND EXISTS (SELECT 1 FROM "CommunityMemberships" WHERE "CommunityId" = {communityId} AND "UserId" = {userId} AND "IsEnabled" AND "IsAdministrator")
            """).SingleAsync(cancellationToken);
        var query = Context.Properties.AsNoTracking().Where(property => property.CommunityId == communityId &&
            Context.CommunityMemberships.Any(member => member.CommunityId == communityId && member.UserId == userId && member.IsAdministrator))
            .Select(property => new { property.Id, property.Name, property.Kind,
                Value = ReadOnlyQuery.Where(value => value.CommunityId == communityId && value.PropertyId == property.Id && value.PolicyRevisionId == policyId)
                    .OrderByDescending(value => value.Version).Select(value => (decimal?)value.Value).FirstOrDefault() });
        if (!string.IsNullOrWhiteSpace(page.Search)) query = query.Where(row => row.Name.Contains(page.Search));
        if (pendingOnly) query = query.Where(row => row.Value == null);
        var ordered = (page.SortBy, page.Descending) switch
        {
            ("kind", false) => query.OrderBy(row => row.Kind), ("kind", true) => query.OrderByDescending(row => row.Kind),
            ("value", false) => query.OrderBy(row => row.Value), ("value", true) => query.OrderByDescending(row => row.Value),
            ("status", false) => query.OrderBy(row => row.Value == null), ("status", true) => query.OrderByDescending(row => row.Value == null),
            (_, true) => query.OrderByDescending(row => row.Name), _ => query.OrderBy(row => row.Name),
        };
        var rows = await ordered.ThenBy(row => row.Id).Skip(page.Offset).Take(page.Limit).ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new((policy?.Model ?? CoefficientModel.Percentage).ToString(), policy?.Version ?? 0, totals.PropertyCount, totals.PendingCount,
            totals.Total, rows.Select(row => new CoefficientReviewRow(row.Id, row.Name, row.Kind.ToString(), row.Value.HasValue ? PropertyCoefficientRevision.Format(row.Value.Value) : null)).ToArray());
    }
    private sealed record ReviewTotals(long PropertyCount, long PendingCount, string Total);
}
