using ComunitApp.Application.Common;
using ComunitApp.Application.Invitations;

namespace ComunitApp.Application.Identity;

public sealed record AdministratorInput(string Email, string? Scope, Guid? CommunityId,
    bool CreateFirstAccount, bool EmailOwnershipVerified, string? Password);
public sealed record SetupAccount(Guid Id, bool EmailConfirmed);
public interface IAdministratorStore
{
    Task<IApplicationTransaction> BeginSerializedAsync(CancellationToken cancellationToken);
    Task<SetupAccount?> FindAsync(string email, CancellationToken cancellationToken);
    Task<bool> AnyAccountsAsync(CancellationToken cancellationToken);
    Task<SetupAccount> CreateConfirmedAsync(string email, string password, CancellationToken cancellationToken);
    Task AssignGlobalAsync(Guid userId, CancellationToken cancellationToken);
    Task AssignLocalAsync(Guid userId, Guid communityId, CancellationToken cancellationToken);
}

public sealed class AdministratorService(IAdministratorStore store)
{
    public async Task RunAsync(AdministratorInput input, CancellationToken cancellationToken)
    {
        await using var transaction = await store.BeginSerializedAsync(cancellationToken);
        var account = await store.FindAsync(input.Email, cancellationToken);
        if (account is null && input.CreateFirstAccount)
        {
            if (await store.AnyAccountsAsync(cancellationToken))
                throw new InvalidOperationException("First-account setup requires an empty user database.");
            if (input.Scope != "global" || !input.EmailOwnershipVerified)
                throw new InvalidOperationException("First-account setup requires global scope and verified email ownership.");
            if (input.Password is null)
                throw new InvalidOperationException("Set Setup__Password through the process environment.");
            account = await store.CreateConfirmedAsync(input.Email, input.Password, cancellationToken);
        }
        if (account?.EmailConfirmed != true)
            throw new InvalidOperationException("A confirmed account is required.");
        if (input.Scope == "global")
            await store.AssignGlobalAsync(account.Id, cancellationToken);
        else if (input.CommunityId.HasValue)
            await store.AssignLocalAsync(account.Id, input.CommunityId.Value, cancellationToken);
        else
            throw new InvalidOperationException("Set Setup__Scope=global or Setup__CommunityId.");
        await transaction.CommitAsync(cancellationToken);
    }
}
