using ComunitApp.Application.Properties;
using ComunitApp.Domain.Communities;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Services;

public sealed class PropertyRepository(CommunityDbContext db) : IPropertyRepository
{
    public async Task<IReadOnlyList<PropertyDetails>> ListAsync(Guid communityId, CancellationToken cancellationToken) =>
        await db.Properties.AsNoTracking().Where(item => item.CommunityId == communityId)
        .OrderBy(item => item.Name).ThenBy(item => item.Id)
        .Select(item => new PropertyDetails(item.Id, item.Name, item.Kind)).ToListAsync(cancellationToken);

    public Task<PropertyDetails?> GetAsync(Guid communityId, Guid propertyId, CancellationToken cancellationToken) =>
        db.Properties.AsNoTracking().Where(item => item.CommunityId == communityId && item.Id == propertyId)
        .Select(item => new PropertyDetails(item.Id, item.Name, item.Kind)).SingleOrDefaultAsync(cancellationToken);

    public async Task AddAsync(Property property, CancellationToken cancellationToken)
    {
        db.Properties.Add(property);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> UpdateAsAdministratorAsync(Guid communityId, Guid propertyId, Guid userId,
        PropertyInput input, CancellationToken cancellationToken) =>
        await db.Properties.Where(item => item.CommunityId == communityId && item.Id == propertyId &&
            db.CommunityMemberships.Any(member => member.CommunityId == item.CommunityId &&
                member.UserId == userId && member.IsAdministrator))
        .ExecuteUpdateAsync(update => update.SetProperty(item => item.Name, input.Name)
            .SetProperty(item => item.Kind, input.Kind), cancellationToken) != 0;
}
