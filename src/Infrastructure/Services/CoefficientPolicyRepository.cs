using ComunitApp.Application.Common;
using ComunitApp.Application.Coefficients;
using ComunitApp.Domain.Coefficients;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComunitApp.Infrastructure.Services;

public sealed class CoefficientPolicyRepository(CommunityDbContext db)
    : BaseRepository<CoefficientPolicyRevision>(db), ICoefficientPolicyRepository
{
    public async Task<CoefficientPolicyState?> GetAsAdministratorAsync(Guid communityId, Guid userId, CancellationToken cancellationToken)
    {
        var state = await Context.CommunityMemberships.AsNoTracking()
            .Where(member => member.CommunityId == communityId && member.UserId == userId && member.IsAdministrator)
            .Select(member => new { Latest = Context.CoefficientPolicyRevisions.Where(item => item.CommunityId == communityId)
                .OrderByDescending(item => item.Version).FirstOrDefault() }).SingleOrDefaultAsync(cancellationToken);
        if (state is null) return null;
        return state.Latest is null ? new(nameof(CoefficientModel.Percentage), 0, null, null)
            : new(state.Latest.Model.ToString(), state.Latest.Version, state.Latest.EffectiveFrom, state.Latest.Reason, state.Latest.Id);
    }

    public async Task<IReadOnlyList<CoefficientPolicyRevisionDetails>> HistoryAsAdministratorAsync(Guid communityId, Guid userId,
        PageQuery page, CancellationToken cancellationToken) =>
        await (from item in ReadOnlyQuery
            where item.CommunityId == communityId && Context.CommunityMemberships.Any(member => member.CommunityId == communityId &&
                member.UserId == userId && member.IsAdministrator)
            join actor in Context.Users on item.ChangedByUserId equals actor.Id
            orderby item.Version descending
            select new { Revision = item, Actor = actor })
            .Skip(page.Offset).Take(page.PageSize).Select(row => new CoefficientPolicyRevisionDetails(row.Revision.Id,
                row.Revision.Model.ToString(), row.Revision.Version, row.Revision.EffectiveFrom, row.Revision.Reason,
                row.Revision.ChangedByUserId, row.Actor.UserName)).ToListAsync(cancellationToken);

    public async Task<WriteStatus> AppendAsAdministratorAsync(CoefficientPolicyRevision revision, long expectedVersion,
        Guid userId, CancellationToken cancellationToken)
    {
        if (expectedVersion < 0 || expectedVersion == long.MaxValue || revision.Version != expectedVersion + 1 || revision.ChangedByUserId != userId)
            throw new ArgumentException("Invalid revision or actor.");
        await using var transaction = await Context.Database.BeginTransactionAsync(cancellationToken);
        await Context.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT 1 FROM "Communities" WHERE "Id" = {revision.CommunityId}
            AND EXISTS (SELECT 1 FROM "CommunityMemberships" WHERE "CommunityId" = {revision.CommunityId} AND "UserId" = {userId} AND "IsEnabled" AND "IsAdministrator")
            FOR UPDATE
            """, cancellationToken);
        try
        {
            var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "CoefficientPolicyRevisions" ("CommunityId", "Id", "Version", "Model", "Reason", "ChangedByUserId", "EffectiveFrom")
                SELECT {revision.CommunityId}, {revision.Id}, {revision.Version}, {revision.Model.ToString()}, {revision.Reason}, {userId}, {revision.EffectiveFrom}
                WHERE EXISTS (SELECT 1 FROM "CommunityMemberships" WHERE "CommunityId" = {revision.CommunityId} AND "UserId" = {userId} AND "IsEnabled" AND "IsAdministrator")
                AND COALESCE((SELECT MAX("Version") FROM "CoefficientPolicyRevisions" WHERE "CommunityId" = {revision.CommunityId}), 0) = {expectedVersion}
                AND NOT EXISTS (SELECT 1 FROM "CoefficientPolicyRevisions" WHERE "CommunityId" = {revision.CommunityId} AND "EffectiveFrom" > {revision.EffectiveFrom})
                """, cancellationToken);
            if (inserted > 0) { await transaction.CommitAsync(cancellationToken); return WriteStatus.Updated; }
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UniqueViolation &&
            exception.ConstraintName == "IX_CoefficientPolicyRevisions_CommunityId_Version")
        { return WriteStatus.Conflict; }
        return await Context.CommunityMemberships.AnyAsync(member => member.CommunityId == revision.CommunityId &&
            member.UserId == userId && member.IsAdministrator, cancellationToken) ? WriteStatus.Conflict : WriteStatus.NotFound;
    }
}
