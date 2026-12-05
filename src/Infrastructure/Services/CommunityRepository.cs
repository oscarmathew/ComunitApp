using ComunitApp.Application.Communities;
using ComunitApp.Domain.Communities;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Services;

public sealed class CommunityRepository(CommunityDbContext db) : ICommunityRepository
{
    public async Task<IReadOnlyList<CommunitySummary>> ListAsync(Guid userId, bool global, CancellationToken cancellationToken) =>
        await db.Communities.AsNoTracking().Where(item => global || db.CommunityMemberships.Any(
            member => member.CommunityId == item.Id && member.UserId == userId))
        .OrderBy(item => item.Name).ThenBy(item => item.Id)
        .Select(item => new CommunitySummary(item.Id, item.Name, item.TimeZoneId,
            db.CommunityMemberships.Any(member => member.CommunityId == item.Id &&
                member.UserId == userId && member.IsAdministrator))).ToListAsync(cancellationToken);

    public Task<CommunityDetails?> GetAsync(Guid communityId, Guid userId, bool global, CancellationToken cancellationToken) =>
        db.Communities.AsNoTracking().Where(item => item.Id == communityId &&
            (global || db.CommunityMemberships.Any(member => member.CommunityId == item.Id && member.UserId == userId)))
        .Select(item => new CommunityDetails(item.Id, item.Name, item.TimeZoneId)).SingleOrDefaultAsync(cancellationToken);

    public Task<bool> IsAdministratorAsync(Guid communityId, Guid userId, CancellationToken cancellationToken) =>
        db.CommunityMemberships.AnyAsync(item => item.CommunityId == communityId &&
            item.UserId == userId && item.IsAdministrator, cancellationToken);

    public async Task AddAsync(Community community, CancellationToken cancellationToken)
    {
        db.Communities.Add(community);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> UpdateAsAdministratorAsync(Guid communityId, Guid userId,
        CommunityInput input, CancellationToken cancellationToken) =>
        await db.Communities.Where(item => item.Id == communityId && db.CommunityMemberships.Any(
            member => member.CommunityId == item.Id && member.UserId == userId && member.IsAdministrator))
        .ExecuteUpdateAsync(update => update.SetProperty(item => item.Name, input.Name)
            .SetProperty(item => item.TimeZoneId, input.TimeZoneId), cancellationToken) != 0;
}
