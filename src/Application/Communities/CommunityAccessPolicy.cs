using ComunitApp.Application.Identity;

namespace ComunitApp.Application.Communities;

public interface ICommunityAccessPolicy
{
    Task<bool> CanReadAsync(Guid communityId, CancellationToken cancellationToken);
    Task<bool> CanAdministerAsync(Guid communityId, CancellationToken cancellationToken);
}
public sealed class CommunityAccessPolicy(ICommunityRepository communities, ICurrentAccount current)
    : ICommunityAccessPolicy
{
    public async Task<bool> CanReadAsync(Guid communityId, CancellationToken cancellationToken)
    {
        var account = await current.GetAsync(cancellationToken);
        return account is not null && await communities.GetAsync(
            communityId, account.Id, account.IsGlobalAdministrator, cancellationToken) is not null;
    }
    public Task<bool> CanAdministerAsync(Guid communityId, CancellationToken cancellationToken) =>
        current.UserId.HasValue ? communities.IsAdministratorAsync(communityId, current.UserId.Value, cancellationToken) :
            Task.FromResult(false);
}
