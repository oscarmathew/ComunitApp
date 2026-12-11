using ComunitApp.Application.Common;
using ComunitApp.Application.Properties;
using ComunitApp.Domain.Communities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComunitApp.Infrastructure.Services;

public sealed class PropertyRepository(CommunityDbContext db) : BaseRepository<Property>(db), IPropertyRepository
{
    public async Task<IReadOnlyList<PropertyDetails>> ListAsync(Guid communityId,
        CancellationToken cancellationToken, PageQuery? page = null, bool includeArchived = false)
    {
        page ??= new();
        var query = ReadOnlyQuery.Where(item => item.CommunityId == communityId && (includeArchived || !item.IsArchived));
        if (!string.IsNullOrWhiteSpace(page.Search))
            query = query.Where(item => item.Name.Contains(page.Search));
        var ordered = (page.SortBy, page.Descending) switch
        {
            ("kind", false) => query.OrderBy(item => item.Kind),
            ("kind", true) => query.OrderByDescending(item => item.Kind),
            (_, true) => query.OrderByDescending(item => item.Name),
            _ => query.OrderBy(item => item.Name),
        };
        return await ordered.ThenBy(item => item.Id)
            .Skip(page.Offset).Take(page.Limit)
            .Select(item => new PropertyDetails(item.Id, item.Name, item.Kind.ToString(), item.Version, item.IsArchived))
            .ToListAsync(cancellationToken);
    }

    public Task<PropertyDetails?> GetAsync(Guid communityId, Guid propertyId, CancellationToken cancellationToken) =>
        ReadOnlyQuery.Where(item => item.CommunityId == communityId && item.Id == propertyId)
        .Select(item => new PropertyDetails(item.Id, item.Name, item.Kind.ToString(), item.Version, item.IsArchived))
        .SingleOrDefaultAsync(cancellationToken);

    public async Task<PropertyWriteStatus> AddAsAdministratorAsync(Property property, Guid userId, CancellationToken cancellationToken)
    {
        // INSERT ... SELECT checks membership in the same statement that inserts the property.
        var kind = property.Kind.ToString();
        try
        {
            var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "Properties" ("CommunityId", "Id", "Name", "Kind", "Version")
                SELECT {property.CommunityId}, {property.Id}, {property.Name}, {kind}, {property.Version}
                WHERE comunitapp_can_administer({property.CommunityId}, {userId})
                """, cancellationToken);
            return inserted == 0 ? PropertyWriteStatus.NotFound : PropertyWriteStatus.Updated;
        }
        catch (PostgresException exception) when (IsDuplicateName(exception))
        {
            return PropertyWriteStatus.DuplicateName;
        }
    }

    public async Task<PropertyWriteStatus> UpdateAsAdministratorAsync(Guid communityId, Guid propertyId, Guid userId,
        PropertyInput input, CancellationToken cancellationToken)
    {
        if (!Property.ValidKind(input.Kind)) throw new DomainRuleException("property.kind.invalid");
        var validated = new Property(communityId, propertyId, input.Name, Enum.Parse<PropertyKind>(input.Kind));
        if (input.Version < 1) throw new DomainRuleException("version.invalid");
        var kind = validated.Kind;
        var authorized = Context.Properties.Where(item => item.CommunityId == communityId && item.Id == propertyId &&
            Context.CanAdminister(item.CommunityId, userId));
        try
        {
            var changed = await authorized.Where(item => item.Version == input.Version)
                .ExecuteUpdateAsync(update => update.SetProperty(item => item.Name, validated.Name)
                    .SetProperty(item => item.Kind, kind).SetProperty(item => item.Version, item => item.Version + 1),
                    cancellationToken);
            if (changed != 0) return PropertyWriteStatus.Updated;
            return await authorized.AnyAsync(cancellationToken) ? PropertyWriteStatus.Conflict : PropertyWriteStatus.NotFound;
        }
        catch (PostgresException exception) when (IsDuplicateName(exception))
        {
            return PropertyWriteStatus.DuplicateName;
        }
    }

    private static bool IsDuplicateName(PostgresException exception) =>
        exception.SqlState == PostgresErrorCodes.UniqueViolation && exception.ConstraintName == "property_name_claims_pkey";

    public async Task<ArchiveStatus> SetArchivedAsAdministratorAsync(Guid communityId, Guid propertyId, Guid userId,
        bool archived, ArchiveInput input, DateTimeOffset at, CancellationToken cancellationToken)
    {
        if (input.Version < 1 || input.Version == long.MaxValue) throw new DomainRuleException("version.invalid");
        var audit = new ArchiveAudit(communityId, ArchiveAudit.PropertyTarget, propertyId, input.Version + 1,
            archived ? ArchiveAudit.Archived : ArchiveAudit.Restored, userId, at, input.Reason);
        await using var transaction = await Context.Database.BeginTransactionAsync(cancellationToken);
        await CommunityUserRepository.LockAsync(Context, communityId, cancellationToken);
        var today = await CommunityCalendar.TodayAsAdministratorAsync(Context, communityId, userId, at, cancellationToken);
        if (!today.HasValue) return ArchiveStatus.NotFound;
        var authorized = Context.Properties.Where(item => item.CommunityId == communityId && item.Id == propertyId &&
            Context.CanAdminister(item.CommunityId, userId));
        var current = await authorized.AsNoTracking().Select(item => new { item.Version, item.IsArchived })
            .SingleOrDefaultAsync(cancellationToken);
        if (current is null) return ArchiveStatus.NotFound;
        if (current.Version != input.Version || current.IsArchived == archived) return ArchiveStatus.Conflict;
        if (archived && await Context.Ownerships.AnyAsync(item => item.CommunityId == communityId &&
                item.PropertyId == propertyId && !item.IsSuperseded && (item.ValidTo == null || item.ValidTo >= today.Value),
                cancellationToken))
            return ArchiveStatus.InUse;
        var changed = await authorized.Where(item => item.Version == input.Version && item.IsArchived != archived)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.IsArchived, archived)
                .SetProperty(item => item.Version, item => item.Version + 1), cancellationToken);
        if (changed == 0) return ArchiveStatus.Conflict;
        Context.ArchiveAudits.Add(audit);
        await Context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ArchiveStatus.Updated;
    }
}
