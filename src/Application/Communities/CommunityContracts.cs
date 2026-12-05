using ComunitApp.Domain.Communities;

namespace ComunitApp.Application.Communities;

public sealed record CommunityDetails(Guid Id, string Name, string TimeZoneId);
public sealed record CommunitySummary(Guid Id, string Name, string TimeZoneId, bool CanInvite);
public sealed record CommunityInput(string Name, string TimeZoneId);
public interface ICommunityRepository
{
    Task<IReadOnlyList<CommunitySummary>> ListAsync(Guid userId, bool global, CancellationToken cancellationToken);
    Task<CommunityDetails?> GetAsync(Guid communityId, Guid userId, bool global, CancellationToken cancellationToken);
    Task<bool> IsAdministratorAsync(Guid communityId, Guid userId, CancellationToken cancellationToken);
    Task AddAsync(Community community, CancellationToken cancellationToken);
    Task<bool> UpdateAsAdministratorAsync(Guid communityId, Guid userId, CommunityInput input,
        CancellationToken cancellationToken);
}
