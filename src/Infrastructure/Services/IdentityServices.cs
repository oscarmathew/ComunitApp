using System.Security.Claims;
using ComunitApp.Application.Identity;
using ComunitApp.Application.Invitations;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace ComunitApp.Infrastructure.Services;

public sealed class CurrentAccount(IHttpContextAccessor http, UserManager<ApplicationUser> users) : ICurrentAccount
{
    public bool IsAuthenticated => http.HttpContext?.User.Identity?.IsAuthenticated == true;
    public Guid? UserId => Guid.TryParse(http.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public async Task<Account?> GetAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (http.HttpContext is null) return null;
        var user = await users.GetUserAsync(http.HttpContext.User);
        return user is null ? null : new(user.Id, await users.IsInRoleAsync(user, "GlobalAdministrator"));
    }
}

public sealed class AccountSessions(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
    ILogger<AccountSessions> logger) : IAccountSessions
{
    public async Task<SignInStatus> SignInAsync(string email, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await users.FindByEmailAsync(email);
        if (user is null) return SignInStatus.Failed;
        var result = await signIn.PasswordSignInAsync(user, password, isPersistent: false, lockoutOnFailure: true);
        if (result.RequiresTwoFactor) return SignInStatus.TwoFactorRequired;
        return result.Succeeded ? SignInStatus.Succeeded : SignInStatus.Failed;
    }

    public async Task<bool> SignInWithSecondFactorAsync(string code, bool isRecoveryCode, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await signIn.GetTwoFactorAuthenticationUserAsync();
        if (user is null) return false;
        var result = isRecoveryCode
            ? await signIn.TwoFactorRecoveryCodeSignInAsync(code)
            : await signIn.TwoFactorAuthenticatorSignInAsync(code, isPersistent: false, rememberClient: false);
        if (result.Succeeded && isRecoveryCode)
            logger.LogWarning("Recovery code used to sign in account {UserId}.", user.Id);
        return result.Succeeded;
    }

    public Task SignOutAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return signIn.SignOutAsync();
    }
}

public sealed class InvitationAccounts(UserManager<ApplicationUser> users) : IInvitationAccounts
{
    public async Task<Guid?> FindByEmailAsync(string email, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return (await users.FindByEmailAsync(email))?.Id;
    }

    public async Task<AccountCreation> CreateAsync(string email, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = email, Email = email, EmailConfirmed = true };
        try
        {
            var result = await users.CreateAsync(user, password);
            return result.Succeeded ? new(user.Id, []) : new(null, result.Errors.Select(error => "identity." + error.Code).ToArray());
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException exception) when (
            exception.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            throw new PersistenceConflictException(exception);
        }
    }
}
