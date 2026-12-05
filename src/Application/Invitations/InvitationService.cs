using System.ComponentModel.DataAnnotations;
using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Application.Invitations;

public sealed class InvitationService(IInvitationRepository invitations, IInvitationAccounts accounts,
    ICommunityRepository communities, ICurrentAccount current, IInvitationTokens tokens, TimeProvider time) : BaseLogic(current)
{
    public async Task<Outcome<IssuedInvitation>> IssueAsync(Guid communityId, string? email, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue || !await communities.IsAdministratorAsync(
                communityId, CurrentUserId.Value, cancellationToken))
            return Outcome<IssuedInvitation>.Fail(Failure.Forbidden);
        email = email?.Trim();
        if (string.IsNullOrEmpty(email) || email.Length > 256 || !new EmailAddressAttribute().IsValid(email))
            return Outcome<IssuedInvitation>.Fail(Failure.Invalid);
        var token = tokens.Create();
        var invitation = new CommunityInvitation
        {
            Id = Guid.NewGuid(), CommunityId = communityId, IssuedByUserId = CurrentUserId.Value,
            Email = email, TokenHash = tokens.Hash(token), ExpiresAt = time.GetUtcNow().AddDays(3),
        };
        await invitations.AddAsync(invitation, cancellationToken);
        return Outcome<IssuedInvitation>.Success(new(token, invitation.ExpiresAt));
    }

    public async Task<Outcome<bool>> AcceptAsync(string? token, string? password, CancellationToken cancellationToken)
    {
        if (token?.Length != 64) return Outcome<bool>.Fail(Failure.Invalid);
        var now = time.GetUtcNow();
        var hash = tokens.Hash(token);
        var invitation = await invitations.FindEligibleAsync(hash, now, cancellationToken);
        if (invitation is null || !invitation.CanBeAcceptedAt(now)) return Outcome<bool>.Fail(Failure.NotFound);
        var userId = await accounts.FindByEmailAsync(invitation.Email, cancellationToken);
        if (userId.HasValue && CurrentUserId != userId) return Outcome<bool>.Fail(Failure.Forbidden);

        await using var transaction = await invitations.BeginAsync(cancellationToken);
        if (!await invitations.ConsumeEligibleAsync(hash, now, cancellationToken))
            return Outcome<bool>.Fail(Failure.NotFound);
        try
        {
            if (!userId.HasValue)
            {
                if (IsAuthenticated || string.IsNullOrEmpty(password) || password.Length > 1024)
                    return Outcome<bool>.Fail(Failure.Invalid);
                var created = await accounts.CreateAsync(invitation.Email, password, cancellationToken);
                if (!created.UserId.HasValue) return Outcome<bool>.Invalid("account", created.Errors);
                userId = created.UserId;
            }

            await invitations.EnsureMembershipAsync(invitation.CommunityId, userId.Value, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Outcome<bool>.Success(true);
        }
        catch (PersistenceConflictException)
        {
            return Outcome<bool>.Fail(Failure.Conflict);
        }
    }
}
