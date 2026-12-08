using ComunitApp.Application.Common;
using ComunitApp.Application.Coefficients;
using ComunitApp.Domain.Coefficients;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComunitApp.Infrastructure.Services;

public sealed class PropertyCoefficientRepository(CommunityDbContext db)
    : BaseRepository<PropertyCoefficientRevision>(db), IPropertyCoefficientRepository
{
    public async Task<PropertyCoefficientSnapshot?> GetAsAdministratorAsync(Guid communityId, Guid propertyId, Guid userId, CancellationToken cancellationToken)
    {
        var state = await Context.Properties.AsNoTracking().Where(property => property.CommunityId == communityId && property.Id == propertyId &&
            Context.CommunityMemberships.Any(member => member.CommunityId == communityId && member.UserId == userId && member.IsAdministrator))
            .Select(property => new { Latest = ReadOnlyQuery.Where(item => item.CommunityId == communityId && item.PropertyId == propertyId)
                .OrderByDescending(item => item.Version).FirstOrDefault() }).SingleOrDefaultAsync(cancellationToken);
        return state is null ? null : state.Latest is null ? new(0, null, null, null) :
            new(state.Latest.Version, state.Latest.PolicyRevisionId, state.Latest.Value, state.Latest.EffectiveFrom);
    }
    public async Task<IReadOnlyList<PropertyCoefficientHistory>> HistoryAsAdministratorAsync(Guid communityId, Guid propertyId, Guid userId,
        PageQuery page, CancellationToken cancellationToken)
    {
        var rows = await (from item in ReadOnlyQuery
            where item.CommunityId == communityId && item.PropertyId == propertyId && Context.CommunityMemberships.Any(member =>
                member.CommunityId == communityId && member.UserId == userId && member.IsAdministrator)
            join policy in Context.CoefficientPolicyRevisions on new { item.CommunityId, Id = item.PolicyRevisionId } equals new { policy.CommunityId, policy.Id }
            join actor in Context.Users on item.ChangedByUserId equals actor.Id
            orderby item.Version descending
            select new { item.Id, item.Version, item.Value, item.Reason, item.ChangedByUserId, item.EffectiveFrom,
                policy.Model, PolicyVersion = policy.Version, Actor = actor.UserName })
            .Skip(page.Offset).Take(page.PageSize).ToListAsync(cancellationToken);
        return rows.Select(row => new PropertyCoefficientHistory(row.Id, row.Model.ToString(), row.PolicyVersion, row.Version,
            PropertyCoefficientRevision.Format(row.Value), row.Reason, row.ChangedByUserId, row.Actor, row.EffectiveFrom)).ToList();
    }
    public async Task<WriteStatus> AppendAsAdministratorAsync(PropertyCoefficientRevision revision, long expectedVersion,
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
                INSERT INTO "PropertyCoefficientRevisions" ("CommunityId", "PropertyId", "Id", "PolicyRevisionId", "Version", "Value", "Reason", "ChangedByUserId", "EffectiveFrom")
                SELECT {revision.CommunityId}, {revision.PropertyId}, {revision.Id}, {revision.PolicyRevisionId}, {revision.Version}, {revision.Value}, {revision.Reason}, {userId}, {revision.EffectiveFrom}
                WHERE EXISTS (SELECT 1 FROM "CommunityMemberships" WHERE "CommunityId" = {revision.CommunityId} AND "UserId" = {userId} AND "IsEnabled" AND "IsAdministrator")
                AND EXISTS (SELECT 1 FROM "Properties" WHERE "CommunityId" = {revision.CommunityId} AND "Id" = {revision.PropertyId})
                AND {revision.PolicyRevisionId} = (SELECT "Id" FROM "CoefficientPolicyRevisions" WHERE "CommunityId" = {revision.CommunityId} ORDER BY "Version" DESC LIMIT 1)
                AND EXISTS (SELECT 1 FROM "CoefficientPolicyRevisions" WHERE "CommunityId" = {revision.CommunityId} AND "Id" = {revision.PolicyRevisionId}
                    AND "EffectiveFrom" <= {revision.EffectiveFrom} AND ("Model" <> 'Percentage' OR {revision.Value} <= 100))
                AND COALESCE((SELECT MAX("Version") FROM "PropertyCoefficientRevisions" WHERE "CommunityId" = {revision.CommunityId} AND "PropertyId" = {revision.PropertyId}), 0) = {expectedVersion}
                AND NOT EXISTS (SELECT 1 FROM "PropertyCoefficientRevisions" WHERE "CommunityId" = {revision.CommunityId} AND "PropertyId" = {revision.PropertyId} AND "EffectiveFrom" > {revision.EffectiveFrom})
                """, cancellationToken);
            if (inserted > 0) { await transaction.CommitAsync(cancellationToken); return WriteStatus.Updated; }
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UniqueViolation &&
            exception.ConstraintName == "IX_PropertyCoefficientRevisions_CommunityId_PropertyId_Version")
        { return WriteStatus.Conflict; }
        return await GetAsAdministratorAsync(revision.CommunityId, revision.PropertyId, userId, cancellationToken) is null ? WriteStatus.NotFound : WriteStatus.Conflict;
    }
}
