using ComunitApp.Application.Common;
using ComunitApp.Application.People;
using ComunitApp.Application.Ownerships;
using ComunitApp.Domain.Ownerships;
using ComunitApp.Domain.Communities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComunitApp.Infrastructure.Services;

public sealed class OwnershipRepository(CommunityDbContext db) : BaseRepository<Ownership>(db), IOwnershipRepository, IPersonOwnershipReader
{
    private IQueryable<Ownership> Authorized(Guid communityId, Guid propertyId, Guid userId) =>
        Context.Ownerships.AsNoTracking().Where(item => item.CommunityId == communityId && item.PropertyId == propertyId &&
            Context.CanAdminister(communityId, userId));

    private IQueryable<OwnershipDetails> Details(IQueryable<Ownership> query) =>
        from item in query
        join person in Context.People on new { item.CommunityId, Id = item.PersonId } equals new { person.CommunityId, person.Id }
        select new OwnershipDetails(item.Id, item.PropertyId, item.PersonId, person.Name, item.ValidFrom, item.ValidTo,
            item.Version, item.CreatedByUserId, item.CreatedAt, item.EndedByUserId, item.EndedAt, item.IsSuperseded);

    public async Task<IReadOnlyList<OwnershipDetails>> ListAsAdministratorAsync(Guid communityId, Guid propertyId,
        Guid userId, PageQuery page, CancellationToken cancellationToken)
    {
        var query = from item in Authorized(communityId, propertyId, userId)
            join person in Context.People on new { item.CommunityId, Id = item.PersonId } equals new { person.CommunityId, person.Id }
            select new { Ownership = item, Person = person };
        if (!string.IsNullOrWhiteSpace(page.Search)) query = query.Where(row => row.Person.Name.Contains(page.Search));
        var ordered = (page.SortBy, page.Descending) switch
        {
            ("name", false) => query.OrderBy(row => row.Person.Name),
            ("name", true) => query.OrderByDescending(row => row.Person.Name),
            ("validTo", false) => query.OrderBy(row => row.Ownership.ValidTo),
            ("validTo", true) => query.OrderByDescending(row => row.Ownership.ValidTo),
            ("validFrom", false) => query.OrderBy(row => row.Ownership.ValidFrom),
            _ => query.OrderByDescending(row => row.Ownership.ValidFrom),
        };
        return await ordered.ThenBy(row => row.Ownership.Id)
            .Skip(page.Offset).Take(page.Limit)
            .Select(row => new OwnershipDetails(row.Ownership.Id, row.Ownership.PropertyId, row.Ownership.PersonId,
                row.Person.Name, row.Ownership.ValidFrom, row.Ownership.ValidTo, row.Ownership.Version,
                row.Ownership.CreatedByUserId, row.Ownership.CreatedAt, row.Ownership.EndedByUserId, row.Ownership.EndedAt, row.Ownership.IsSuperseded))
            .ToListAsync(cancellationToken);
    }

    public Task<OwnershipDetails?> GetAsAdministratorAsync(Guid communityId, Guid propertyId, Guid ownershipId,
        Guid userId, CancellationToken cancellationToken) =>
        Details(Authorized(communityId, propertyId, userId).Where(item => item.Id == ownershipId))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<WriteStatus> AddAsAdministratorAsync(Ownership ownership, Guid userId, CancellationToken cancellationToken)
    {
        await using var transaction = await Context.Database.BeginTransactionAsync(cancellationToken);
        await CommunityUserRepository.LockAsync(Context, ownership.CommunityId, cancellationToken);
        var result = await InsertAsync(ownership, userId, cancellationToken);
        if (result == WriteStatus.Updated) await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private async Task<WriteStatus> InsertAsync(Ownership ownership, Guid userId, CancellationToken cancellationToken)
    {
        if (ownership.IsSuperseded) throw new DomainRuleException("ownership.superseded");
        if (ownership.CreatedByUserId != userId) throw new ArgumentException("Ownership actor must match the administrator.");
        try
        {
            var changed = await Context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "Ownerships" ("CommunityId", "Id", "PropertyId", "PersonId", "ValidFrom", "ValidTo", "Version", "CreatedByUserId", "CreatedAt", "EndedByUserId", "EndedAt")
                SELECT {ownership.CommunityId}, {ownership.Id}, {ownership.PropertyId}, {ownership.PersonId},
                    {ownership.ValidFrom}, {ownership.ValidTo}, {ownership.Version}, {userId}, {ownership.CreatedAt},
                    {ownership.EndedByUserId}, {ownership.EndedAt}
                WHERE comunitapp_can_administer({ownership.CommunityId}, {userId})
                AND EXISTS (SELECT 1 FROM "Properties" WHERE "CommunityId" = {ownership.CommunityId} AND "Id" = {ownership.PropertyId} AND NOT "IsArchived")
                AND EXISTS (SELECT 1 FROM "People" WHERE "CommunityId" = {ownership.CommunityId} AND "Id" = {ownership.PersonId} AND NOT "IsArchived")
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
        var changed = await query.Where(item => item.Version == input.Version && !item.IsSuperseded && item.ValidTo == null &&
            input.ValidTo >= item.ValidFrom && endedAt >= item.CreatedAt).ExecuteUpdateAsync(update => update
                .SetProperty(item => item.ValidTo, input.ValidTo)
                .SetProperty(item => item.EndedByUserId, userId)
                .SetProperty(item => item.EndedAt, endedAt)
                .SetProperty(item => item.Version, item => item.Version + 1), cancellationToken);
        if (changed != 0) return WriteStatus.Updated;
        return await query.AnyAsync(cancellationToken) ? WriteStatus.Conflict : WriteStatus.NotFound;
    }
    public async Task<WriteStatus> CorrectAsAdministratorAsync(Ownership replacement, Guid originalOwnershipId, long originalVersion,
        string reason, Guid userId, CancellationToken cancellationToken)
    {
        if (!OwnershipCorrection.ValidReason(reason)) throw new DomainRuleException("ownership.correction.reason.invalid");
        if (originalVersion < 1 || originalVersion == long.MaxValue) throw new DomainRuleException("version.invalid");
        await using var transaction = await Context.Database.BeginTransactionAsync(cancellationToken);
        await CommunityUserRepository.LockAsync(Context, replacement.CommunityId, cancellationToken);
        var original = Authorized(replacement.CommunityId, replacement.PropertyId, userId).Where(item => item.Id == originalOwnershipId);
        var changed = await original.Where(item => !item.IsSuperseded && item.Version == originalVersion &&
            item.CreatedAt <= replacement.CreatedAt && (item.EndedAt == null || item.EndedAt <= replacement.CreatedAt)).ExecuteUpdateAsync(update => update
                .SetProperty(item => item.IsSuperseded, true)
                .SetProperty(item => item.Version, item => item.Version + 1), cancellationToken);
        if (changed == 0) return await original.AnyAsync(cancellationToken) ? WriteStatus.Conflict : WriteStatus.NotFound;
        var status = await InsertAsync(replacement, userId, cancellationToken);
        if (status != WriteStatus.Updated) return status;
        var originalDetails = await GetAsAdministratorAsync(replacement.CommunityId, replacement.PropertyId, originalOwnershipId, userId, cancellationToken);
        var replacementDetails = await GetAsAdministratorAsync(replacement.CommunityId, replacement.PropertyId, replacement.Id, userId, cancellationToken);
        if (originalDetails is null || replacementDetails is null) return WriteStatus.NotFound;
        var audit = new OwnershipCorrection(replacement.CommunityId, Guid.NewGuid(), replacement.PropertyId,
            originalOwnershipId, replacement.Id, originalVersion, reason, userId, replacement.CreatedAt,
            originalDetails.PersonName, replacementDetails.PersonName, replacement.ValidTo);
        var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "OwnershipCorrections" ("CommunityId", "Id", "PropertyId", "OriginalOwnershipId", "ReplacementOwnershipId",
                "OriginalVersion", "Reason", "CorrectedByUserId", "CorrectedAt", "OriginalPersonName", "ReplacementPersonName", "ReplacementValidTo")
            SELECT {audit.CommunityId}, {audit.Id}, {audit.PropertyId}, {audit.OriginalOwnershipId}, {audit.ReplacementOwnershipId},
                {audit.OriginalVersion}, {audit.Reason}, {audit.CorrectedByUserId}, {audit.CorrectedAt},
                {audit.OriginalPersonName}, {audit.ReplacementPersonName}, {audit.ReplacementValidTo}
            WHERE comunitapp_can_administer({audit.CommunityId}, {userId})
            """, cancellationToken);
        if (inserted == 0) return WriteStatus.NotFound;
        await transaction.CommitAsync(cancellationToken);
        return WriteStatus.Updated;
    }

    public async Task<IReadOnlyList<OwnershipCorrectionDetails>> ListCorrectionsAsAdministratorAsync(Guid communityId, Guid propertyId,
        Guid userId, PageQuery page, CancellationToken cancellationToken)
    {
        var query = from correction in Context.OwnershipCorrections.AsNoTracking()
            where correction.CommunityId == communityId && correction.PropertyId == propertyId &&
                Context.CanAdminister(communityId, userId)
            join original in Context.Ownerships on new { correction.CommunityId, Id = correction.OriginalOwnershipId } equals new { original.CommunityId, original.Id }
            join replacement in Context.Ownerships on new { correction.CommunityId, Id = correction.ReplacementOwnershipId } equals new { replacement.CommunityId, replacement.Id }
            join actor in Context.Users on correction.CorrectedByUserId equals actor.Id
            select new { Correction = correction, Original = original, Replacement = replacement, Actor = actor };
        if (!string.IsNullOrWhiteSpace(page.Search)) query = query.Where(row => row.Correction.Reason.Contains(page.Search));
        return await query.OrderByDescending(row => row.Correction.CorrectedAt).ThenBy(row => row.Correction.Id)
            .Skip(page.Offset).Take(page.Limit).Select(row => new OwnershipCorrectionDetails(row.Correction.Id,
                row.Original.Id, row.Replacement.Id, row.Correction.OriginalPersonName, row.Original.ValidFrom, row.Original.ValidTo,
                row.Correction.ReplacementPersonName, row.Replacement.ValidFrom, row.Correction.ReplacementValidTo, row.Correction.Reason,
                row.Correction.CorrectedByUserId, row.Actor.UserName, row.Correction.CorrectedAt)).ToListAsync(cancellationToken);
    }

    async Task<IReadOnlyList<PersonOwnershipDetails>> IPersonOwnershipReader.ListAsAdministratorAsync(Guid communityId, Guid personId,
        Guid userId, PageQuery page, CancellationToken cancellationToken)
    {
        var query = from ownership in Context.Ownerships.AsNoTracking()
            where ownership.CommunityId == communityId && ownership.PersonId == personId &&
                Context.CanAdminister(communityId, userId)
            join property in Context.Properties on new { ownership.CommunityId, Id = ownership.PropertyId } equals new { property.CommunityId, property.Id }
            select new { Ownership = ownership, Property = property };
        if (!string.IsNullOrWhiteSpace(page.Search)) query = query.Where(row => row.Property.Name.Contains(page.Search));
        var ordered = (page.SortBy, page.Descending) switch
        {
            ("kind", false) => query.OrderBy(row => row.Property.Kind),
            ("kind", true) => query.OrderByDescending(row => row.Property.Kind),
            ("validFrom", false) => query.OrderBy(row => row.Ownership.ValidFrom),
            ("validFrom", true) => query.OrderByDescending(row => row.Ownership.ValidFrom),
            ("validTo", false) => query.OrderBy(row => row.Ownership.ValidTo),
            ("validTo", true) => query.OrderByDescending(row => row.Ownership.ValidTo),
            ("status", false) => query.OrderBy(row => row.Ownership.IsSuperseded),
            ("status", true) => query.OrderByDescending(row => row.Ownership.IsSuperseded),
            (_, true) => query.OrderByDescending(row => row.Property.Name),
            _ => query.OrderBy(row => row.Property.Name),
        };
        return await ordered.ThenByDescending(row => row.Ownership.ValidFrom).ThenBy(row => row.Ownership.Id)
            .Skip(page.Offset).Take(page.Limit).Select(row => new PersonOwnershipDetails(row.Ownership.Id,
                row.Property.Id, row.Property.Name, row.Property.Kind.ToString(), row.Ownership.ValidFrom, row.Ownership.ValidTo, row.Ownership.IsSuperseded))
            .ToListAsync(cancellationToken);
    }

}
