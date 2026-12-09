using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Application.Invitations;

public sealed class InvitationService(IInvitationRepository invitations, IInvitationAccounts accounts,
    ICommunityAccessPolicy access, ICurrentAccount current, IInvitationTokens tokens, TimeProvider time, ICommunityUserRepository communityUsers) : BaseLogic(current)
{
    public async Task<Outcome<IssuedInvitation>> IssueAsync(Guid communityId, Guid personId, string? email, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(communityId, cancellationToken))
            return Outcome<IssuedInvitation>.Fail(Failure.Forbidden);
        if (personId == Guid.Empty) return Outcome<IssuedInvitation>.Invalid("personId", "person.id.invalid");
        var person = await communityUsers.GetAsync(communityId, personId, CurrentUserId.Value, cancellationToken);
        if (person is null) return Outcome<IssuedInvitation>.Fail(Failure.NotFound);
        if (person.IsArchived) return Outcome<IssuedInvitation>.Fail(Failure.Conflict);
        if (person.UserId.HasValue) return Outcome<IssuedInvitation>.Fail(Failure.Conflict);
        email = email?.Trim();
        var invalid = Validation.Check<IssuedInvitation, EmailInput>(new EmailInputValidator(), new(email));
        if (invalid is not null) return invalid;
        var issuedAt = time.GetUtcNow();
        var token = tokens.Create();
        var invitation = new CommunityInvitation(Guid.NewGuid(), communityId, CurrentUserId.Value, personId, email!, tokens.Hash(token), issuedAt.AddDays(3));
        if (!await invitations.AddAsAdministratorAsync(invitation, issuedAt, cancellationToken))
            return Outcome<IssuedInvitation>.Fail(Failure.Forbidden);
        return Outcome<IssuedInvitation>.Success(new(token, invitation.ExpiresAt));
    }

    public async Task<Outcome<bool>> AcceptAsync(string? token, string? password, CancellationToken cancellationToken)
    {
        var invalid = Validation.Check<bool, AcceptInput>(new AcceptInputValidator(), new(token));
        if (invalid is not null) return invalid;
        var now = time.GetUtcNow();
        var hash = tokens.Hash(token!);
        var invitation = await invitations.FindEligibleAsync(hash, now, cancellationToken);
        if (invitation is null || !invitation.CanBeAcceptedAt(now)) return Outcome<bool>.Fail(Failure.NotFound);
        var userId = await accounts.FindByEmailAsync(invitation.Email, cancellationToken);
        if (userId.HasValue && CurrentUserId != userId) return Outcome<bool>.Fail(Failure.Forbidden);

        await using var transaction = await invitations.BeginAsync(communityId: invitation.CommunityId, cancellationToken);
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

            await invitations.EnsureMembershipAsync(invitation, userId.Value, now, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Outcome<bool>.Success(true);
        }
        catch (PersistenceConflictException)
        {
            return Outcome<bool>.Fail(Failure.Conflict);
        }
    }
}
