using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Domain.Communities;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Services;

public sealed class CommunityRepository(CommunityDbContext db) : BaseRepository<Community>(db), ICommunityRepository
{
    public async Task<IReadOnlyList<CommunitySummary>> ListAsync(Guid userId, bool global,
        CancellationToken cancellationToken, PageQuery? page = null)
    {
        page ??= new();
        var query = ReadOnlyQuery.Where(item => global || Context.CommunityMemberships.Any(
            member => member.CommunityId == item.Id && member.UserId == userId));
        if (!string.IsNullOrWhiteSpace(page.Search))
            query = query.Where(item => item.Name.Contains(page.Search));
        var ordered = page.Descending ? query.OrderByDescending(item => item.Name) : query.OrderBy(item => item.Name);
        return await ordered.ThenBy(item => item.Id)
            .Skip(page.Offset).Take(page.Limit)
            .Select(item => new CommunitySummary(item.Id, item.Name, item.TimeZoneId,
                Context.CanAdminister(item.Id, userId), item.Version,
                Context.CommunitySetups.Where(setup => setup.CommunityId == item.Id).Select(setup => setup.Status).FirstOrDefault()
                    ?? CommunitySetupStatus.Active)).ToListAsync(cancellationToken);
    }

    public Task<CommunityDetails?> GetAsync(Guid communityId, Guid userId, bool global, CancellationToken cancellationToken) =>
        ReadOnlyQuery.Where(item => item.Id == communityId &&
            (global || Context.CommunityMemberships.Any(member => member.CommunityId == item.Id && member.UserId == userId)))
        .Select(item => new CommunityDetails(item.Id, item.Name, item.TimeZoneId, item.Version,
            Context.CanAdminister(item.Id, userId),
            Context.CommunitySetups.Where(setup => setup.CommunityId == item.Id).Select(setup => setup.Status).FirstOrDefault()
                ?? CommunitySetupStatus.Active)).SingleOrDefaultAsync(cancellationToken);

    public Task<bool> IsAdministratorAsync(Guid communityId, Guid userId, CancellationToken cancellationToken) =>
        Context.Communities.AnyAsync(_ => Context.CanAdminister(communityId, userId), cancellationToken);

    public async Task AddAsync(Community community, CommunitySetup setup, CancellationToken cancellationToken)
    {
        Context.Communities.Add(community);
        Context.CommunitySetups.Add(setup);
        await Context.SaveChangesAsync(cancellationToken);
    }

    public async Task<WriteStatus> UpdateAsAdministratorAsync(Guid communityId, Guid userId,
        CommunityInput input, CancellationToken cancellationToken)
    {
        var validated = new Community(communityId, input.Name, input.TimeZoneId);
        if (input.Version < 1) throw new DomainRuleException("version.invalid");
        var authorized = Context.Communities.Where(item => item.Id == communityId && Context.CanAdminister(item.Id, userId));
        var changed = await authorized.Where(item => item.Version == input.Version)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.Name, validated.Name)
                .SetProperty(item => item.TimeZoneId, validated.TimeZoneId)
                .SetProperty(item => item.Version, item => item.Version + 1), cancellationToken);
        if (changed != 0) return WriteStatus.Updated;
        return await authorized.AnyAsync(cancellationToken) ? WriteStatus.Conflict : WriteStatus.NotFound;
    }
}
