using ComunitApp.Application.Common;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Application.Invitations;

public sealed record IssuedInvitation(string Token, DateTimeOffset ExpiresAt);
public sealed record AccountCreation(Guid? UserId, string[] Errors);
public interface IInvitationAccounts
{
    Task<Guid?> FindByEmailAsync(string email, CancellationToken cancellationToken);
    Task<AccountCreation> CreateAsync(string email, string password, CancellationToken cancellationToken);
}
public interface IInvitationRepository
{
    Task<bool> AddAsAdministratorAsync(CommunityInvitation invitation, DateTimeOffset issuedAt, CancellationToken cancellationToken);
    Task<CommunityInvitation?> FindEligibleAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken);
    Task<IApplicationTransaction> BeginAsync(Guid communityId, CancellationToken cancellationToken);
    Task<bool> ConsumeEligibleAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken);
    Task EnsureMembershipAsync(CommunityInvitation invitation, Guid userId, DateTimeOffset at, CancellationToken cancellationToken);
}
public sealed class PersistenceConflictException(Exception inner) : Exception("Concurrent persistence conflict.", inner);
public interface IInvitationTokens
{
    string Create();
    string Hash(string token);
}
