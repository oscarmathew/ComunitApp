using ComunitApp.Application.Common;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Application.Communities;

public sealed record CommunityDetails(Guid Id, string Name, string TimeZoneId, long Version = 1, bool CanInvite = false,
    string SetupStatus = CommunitySetupStatus.Active);
public sealed record CommunitySummary(Guid Id, string Name, string TimeZoneId, bool CanInvite, long Version = 1,
    string SetupStatus = CommunitySetupStatus.Active);
public sealed record CommunityInput(string Name, string TimeZoneId, long Version = 1);
public interface ICommunityRepository
{
    Task<IReadOnlyList<CommunitySummary>> ListAsync(Guid userId, bool global, CancellationToken cancellationToken, PageQuery? page = null);
    Task<CommunityDetails?> GetAsync(Guid communityId, Guid userId, bool global, CancellationToken cancellationToken);
    Task<bool> IsAdministratorAsync(Guid communityId, Guid userId, CancellationToken cancellationToken);
    Task AddAsync(Community community, CommunitySetup setup, CancellationToken cancellationToken);
    Task<WriteStatus> UpdateAsAdministratorAsync(Guid communityId, Guid userId, CommunityInput input,
        CancellationToken cancellationToken);
}
