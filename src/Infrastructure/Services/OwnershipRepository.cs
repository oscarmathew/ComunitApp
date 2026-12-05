using ComunitApp.Application.Common;
using ComunitApp.Application.Ownerships;
using ComunitApp.Domain.Ownerships;
using ComunitApp.Domain.Communities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComunitApp.Infrastructure.Services;

public sealed class OwnershipRepository(CommunityDbContext db) : BaseRepository<Ownership>(db), IOwnershipRepository
{
    private IQueryable<Ownership> Authorized(Guid communityId, Guid propertyId, Guid userId) =>
        Context.Ownerships.AsNoTracking().Where(item => item.CommunityId == communityId && item.PropertyId == propertyId &&
            Context.CommunityMemberships.Any(member => member.CommunityId == communityId &&
                member.UserId == userId && member.IsAdministrator));

    private IQueryable<OwnershipDetails> Details(IQueryable<Ownership> query) =>
        from item in query
        join person in Context.People on new { item.CommunityId, Id = item.PersonId } equals new { person.CommunityId, person.Id }
        select new OwnershipDetails(item.Id, item.PropertyId, item.PersonId, person.Name, item.ValidFrom, item.ValidTo,
            item.Version, item.CreatedByUserId, item.CreatedAt, item.EndedByUserId, item.EndedAt);

    public async Task<IReadOnlyList<OwnershipDetails>> ListAsAdministratorAsync(Guid communityId, Guid propertyId,
        Guid userId, PageQuery page, CancellationToken cancellationToken)
    {
        var query = from item in Authorized(communityId, propertyId, userId)
            join person in Context.People on new { item.CommunityId, Id = item.PersonId } equals new { person.CommunityId, person.Id }
            select new { Ownership = item, Person = person };
        if (!string.IsNullOrWhiteSpace(page.Search)) query = query.Where(row => row.Person.Name.Contains(page.Search));
        return await query.OrderByDescending(row => row.Ownership.ValidFrom).ThenBy(row => row.Ownership.Id)
            .Skip(page.Offset).Take(page.PageSize)
            .Select(row => new OwnershipDetails(row.Ownership.Id, row.Ownership.PropertyId, row.Ownership.PersonId,
                row.Person.Name, row.Ownership.ValidFrom, row.Ownership.ValidTo, row.Ownership.Version,
                row.Ownership.CreatedByUserId, row.Ownership.CreatedAt, row.Ownership.EndedByUserId, row.Ownership.EndedAt))
            .ToListAsync(cancellationToken);
    }

    public Task<OwnershipDetails?> GetAsAdministratorAsync(Guid communityId, Guid propertyId, Guid ownershipId,
        Guid userId, CancellationToken cancellationToken) =>
        Details(Authorized(communityId, propertyId, userId).Where(item => item.Id == ownershipId))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<WriteStatus> AddAsAdministratorAsync(Ownership ownership, Guid userId, CancellationToken cancellationToken)
    {
        if (ownership.CreatedByUserId != userId) throw new ArgumentException("Ownership actor must match the administrator.");
        try
        {
            var changed = await Context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "Ownerships" ("CommunityId", "Id", "PropertyId", "PersonId", "ValidFrom", "ValidTo", "Version", "CreatedByUserId", "CreatedAt", "EndedByUserId", "EndedAt")
                SELECT {ownership.CommunityId}, {ownership.Id}, {ownership.PropertyId}, {ownership.PersonId},
                    {ownership.ValidFrom}, {ownership.ValidTo}, {ownership.Version}, {userId}, {ownership.CreatedAt},
                    {ownership.EndedByUserId}, {ownership.EndedAt}
                WHERE EXISTS (SELECT 1 FROM "CommunityMemberships" WHERE "CommunityId" = {ownership.CommunityId}
                    AND "UserId" = {userId} AND "IsAdministrator")
                AND EXISTS (SELECT 1 FROM "Properties" WHERE "CommunityId" = {ownership.CommunityId} AND "Id" = {ownership.PropertyId})
                AND EXISTS (SELECT 1 FROM "People" WHERE "CommunityId" = {ownership.CommunityId} AND "Id" = {ownership.PersonId})
                """, cancellationToken);
            return changed == 0 ? WriteStatus.NotFound : WriteStatus.Updated;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.ExclusionViolation &&
            exception.ConstraintName == "EX_Ownerships_Period")
        {
            return WriteStatus.Conflict;
        }
    }

    public async Task<WriteStatus> EndAsAdministratorAsync(Guid communityId, Guid propertyId, Guid ownershipId,
        Guid userId, EndOwnershipInput input, DateTimeOffset endedAt, CancellationToken cancellationToken)
    {
        if (input.Version < 1 || input.Version == long.MaxValue) throw new DomainRuleException("version.invalid");
        if (endedAt.Offset != TimeSpan.Zero) throw new DomainRuleException("ownership.audit.invalid");
        var query = Authorized(communityId, propertyId, userId).Where(item => item.Id == ownershipId);
        var changed = await query.Where(item => item.Version == input.Version && item.ValidTo == null &&
            input.ValidTo >= item.ValidFrom && endedAt >= item.CreatedAt).ExecuteUpdateAsync(update => update
                .SetProperty(item => item.ValidTo, input.ValidTo)
                .SetProperty(item => item.EndedByUserId, userId)
                .SetProperty(item => item.EndedAt, endedAt)
                .SetProperty(item => item.Version, item => item.Version + 1), cancellationToken);
        if (changed != 0) return WriteStatus.Updated;
        return await query.AnyAsync(cancellationToken) ? WriteStatus.Conflict : WriteStatus.NotFound;
    }
}
