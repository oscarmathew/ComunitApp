using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Application.Invitations;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ComunitApp.Infrastructure.Services;

public sealed class AdministratorStore(CommunityDbContext db, UserManager<ApplicationUser> users,
    RoleManager<IdentityRole<Guid>> roles) : IAdministratorStore
{
    public async Task<IApplicationTransaction> BeginSerializedAsync(CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(81423601)", cancellationToken);
            return new SetupTransaction(transaction);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    public async Task<SetupAccount?> FindAsync(string email, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await users.FindByEmailAsync(email);
        return user is null ? null : new(user.Id, user.EmailConfirmed);
    }

    public Task<bool> AnyAccountsAsync(CancellationToken cancellationToken) => db.Users.AnyAsync(cancellationToken);

    public async Task<SetupAccount> CreateConfirmedAsync(string email, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = new ApplicationUser { Id = Guid.NewGuid(), Email = email, UserName = email, EmailConfirmed = true };
        EnsureSuccess(await users.CreateAsync(user, password));
        return new(user.Id, user.EmailConfirmed);
    }

    public async Task AssignGlobalAsync(Guid userId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw new InvalidOperationException("Account not found.");
        const string role = "GlobalAdministrator";
        if (!await roles.RoleExistsAsync(role))
            EnsureSuccess(await roles.CreateAsync(new IdentityRole<Guid>(role)));
        if (!await users.IsInRoleAsync(user, role))
            EnsureSuccess(await users.AddToRoleAsync(user, role));
    }

    public async Task AssignLocalAsync(Guid userId, Guid communityId, CancellationToken cancellationToken)
    {
        await CommunityUserRepository.LockAsync(db, communityId, cancellationToken);
        var membership = await db.CommunityMemberships.SingleAsync(
            item => item.CommunityId == communityId && item.UserId == userId, cancellationToken);
        if (membership.IsAdministrator) return;
        membership.AssignAdministrator();
        db.CommunityAccessAudits.Add(new ComunitApp.Domain.Communities.CommunityAccessAudit(communityId, membership.PersonId,
            userId, "Membership", membership.Version + 1, "LocalRoleAssigned", null, "LocalOperator", DateTimeOffset.UtcNow,
            "Assignació local d'administració", membership.IsEnabled, true));
        await db.SaveChangesAsync(cancellationToken);
    }

    private static void EnsureSuccess(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(", ", result.Errors.Select(error => error.Code)));
    }

    private sealed class SetupTransaction(IDbContextTransaction transaction) : IApplicationTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken) => transaction.CommitAsync(cancellationToken);
        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
