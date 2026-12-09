using ComunitApp.Application.Common;
using FluentValidation;
namespace ComunitApp.Application.Identity;

public sealed record CommunityUserDetails(Guid PersonId, string PersonName, string? ContactEmail, Guid? UserId, string? LoginEmail,
    bool IsEnabled, bool IsAdministrator, long Version, Guid? InvitationId, DateTimeOffset? InvitationExpiresAt, long? InvitationVersion, string? InvitedEmail, bool IsSelf, bool IsArchived = false);
public sealed record CommunityUserChange(long Version, bool Enabled, bool? Administrator, string Reason);
public sealed record InvitationRevoke(long Version, string Reason);
public sealed record CommunityAccessHistory(string Action, string Source, long Version, DateTimeOffset At, string Reason, bool? Enabled, bool? IsAdministrator, Guid? ActorUserId = null, string? ActorName = null);
public interface ICommunityUserRepository
{
    Task<IReadOnlyList<CommunityUserDetails>> ListAsync(Guid community, Guid actor, PageQuery page, CancellationToken ct);
    Task<CommunityUserDetails?> GetAsync(Guid community, Guid person, Guid actor, CancellationToken ct);
    Task<WriteStatus> ChangeAsync(Guid community, Guid person, Guid actor, CommunityUserChange change, DateTimeOffset at, CancellationToken ct);
    Task<WriteStatus> RevokeInvitationAsync(Guid community, Guid person, Guid invitation, Guid actor, InvitationRevoke input, DateTimeOffset at, CancellationToken ct);
    Task<IReadOnlyList<CommunityAccessHistory>> HistoryAsync(Guid community, Guid person, Guid actor, PageQuery page, CancellationToken ct);
}
public sealed class CommunityUserChangeValidator : AbstractValidator<CommunityUserChange>
{
    public CommunityUserChangeValidator()
    {
        RuleFor(x => x.Version).InclusiveBetween(1, long.MaxValue - 1).WithErrorCode("version.invalid");
        RuleFor(x => x.Reason).Must(reason => !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= 1000).WithErrorCode("communityAccess.reason.invalid");
    }
}
public sealed class InvitationRevokeValidator : AbstractValidator<InvitationRevoke>
{
    public InvitationRevokeValidator()
    {
        RuleFor(x => x.Version).InclusiveBetween(1, long.MaxValue - 1).WithErrorCode("version.invalid");
        RuleFor(x => x.Reason).Must(reason => !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= 1000).WithErrorCode("communityAccess.reason.invalid");
    }
}
