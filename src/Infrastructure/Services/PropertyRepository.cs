using ComunitApp.Application.Common;
using ComunitApp.Application.Properties;
using ComunitApp.Domain.Communities;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Services;

public sealed class PropertyRepository(CommunityDbContext db) : BaseRepository<Property>(db), IPropertyRepository
{
    public async Task<IReadOnlyList<PropertyDetails>> ListAsync(Guid communityId,
        CancellationToken cancellationToken, PageQuery? page = null)
    {
        page ??= new();
        var query = ReadOnlyQuery.Where(item => item.CommunityId == communityId);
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
            .Select(item => new PropertyDetails(item.Id, item.Name, item.Kind.ToString(), item.Version))
            .ToListAsync(cancellationToken);
    }

    public Task<PropertyDetails?> GetAsync(Guid communityId, Guid propertyId, CancellationToken cancellationToken) =>
        ReadOnlyQuery.Where(item => item.CommunityId == communityId && item.Id == propertyId)
        .Select(item => new PropertyDetails(item.Id, item.Name, item.Kind.ToString(), item.Version))
        .SingleOrDefaultAsync(cancellationToken);

    public async Task<bool> AddAsAdministratorAsync(Property property, Guid userId, CancellationToken cancellationToken)
    {
        // INSERT ... SELECT checks membership in the same statement that inserts the property.
        var kind = property.Kind.ToString();
        return await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Properties" ("CommunityId", "Id", "Name", "Kind", "Version")
            SELECT {property.CommunityId}, {property.Id}, {property.Name}, {kind}, {property.Version}
            WHERE EXISTS (
                SELECT 1 FROM "CommunityMemberships"
                WHERE "CommunityId" = {property.CommunityId} AND "UserId" = {userId} AND "IsEnabled" AND "IsAdministrator")
            """, cancellationToken) != 0;
    }

    public async Task<WriteStatus> UpdateAsAdministratorAsync(Guid communityId, Guid propertyId, Guid userId,
        PropertyInput input, CancellationToken cancellationToken)
    {
        if (!Property.ValidKind(input.Kind)) throw new DomainRuleException("property.kind.invalid");
        var validated = new Property(communityId, propertyId, input.Name, Enum.Parse<PropertyKind>(input.Kind));
        if (input.Version < 1) throw new DomainRuleException("version.invalid");
        var kind = validated.Kind;
        var authorized = Context.Properties.Where(item => item.CommunityId == communityId && item.Id == propertyId &&
            Context.CommunityMemberships.Any(member => member.CommunityId == item.CommunityId &&
                member.UserId == userId && member.IsAdministrator));
        var changed = await authorized.Where(item => item.Version == input.Version)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.Name, validated.Name)
                .SetProperty(item => item.Kind, kind).SetProperty(item => item.Version, item => item.Version + 1),
                cancellationToken);
        if (changed != 0) return WriteStatus.Updated;
        return await authorized.AnyAsync(cancellationToken) ? WriteStatus.Conflict : WriteStatus.NotFound;
    }
}
