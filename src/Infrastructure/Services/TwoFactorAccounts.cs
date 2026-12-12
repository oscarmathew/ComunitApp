using System.Text;
using ComunitApp.Application.Identity;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ComunitApp.Infrastructure.Services;

public sealed class TwoFactorOptions
{
    public bool RequireGlobalAdministratorTwoFactor { get; set; } = true;
}

public sealed class TwoFactorAccounts(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
    IOptions<TwoFactorOptions> options, ILogger<TwoFactorAccounts> logger) : ITwoFactorAccounts
{
    private const string Issuer = "ComunitAPP";
    private const int RecoveryCodeCount = 10;

    public async Task<TwoFactorStatus?> GetStatusAsync(Guid userId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return null;
        var required = options.Value.RequireGlobalAdministratorTwoFactor && await users.IsInRoleAsync(user, "GlobalAdministrator");
        var left = user.TwoFactorEnabled ? await users.CountRecoveryCodesAsync(user) : 0;
        return new(user.TwoFactorEnabled, left, required);
    }

    public async Task<AuthenticatorSetup?> ResetAuthenticatorAsync(Guid userId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || user.TwoFactorEnabled) return null;
        var reset = await users.ResetAuthenticatorKeyAsync(user);
        if (!reset.Succeeded) return null;
        await signIn.RefreshSignInAsync(user);
        var key = await users.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key)) return null;
        var label = Uri.EscapeDataString($"{Issuer}:{user.Email}");
        var uri = $"otpauth://totp/{label}?secret={key}&issuer={Uri.EscapeDataString(Issuer)}&digits=6";
        return new(FormatKey(key), uri);
    }

    public async Task<IReadOnlyList<string>?> EnableAsync(Guid userId, string code, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || user.TwoFactorEnabled || string.IsNullOrEmpty(await users.GetAuthenticatorKeyAsync(user))) return null;
        if (!await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, code)) return null;
        var enabled = await users.SetTwoFactorEnabledAsync(user, true);
        if (!enabled.Succeeded) return null;
        var codes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount))?.ToArray();
        await signIn.RefreshSignInAsync(user);
        logger.LogInformation("Two-factor authentication enabled for account {UserId}.", user.Id);
        return codes;
    }

    public async Task<IReadOnlyList<string>?> RegenerateRecoveryCodesAsync(Guid userId, string code, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || !user.TwoFactorEnabled) return null;
        if (!await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, code)) return null;
        var codes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount))?.ToArray();
        logger.LogInformation("Two-factor recovery codes regenerated for account {UserId}.", user.Id);
        return codes;
    }

    public async Task<bool> DisableAsync(Guid userId, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || !await users.CheckPasswordAsync(user, password)) return false;
        var disabled = await users.SetTwoFactorEnabledAsync(user, false);
        if (!disabled.Succeeded) return false;
        await users.ResetAuthenticatorKeyAsync(user);
        await signIn.RefreshSignInAsync(user);
        logger.LogInformation("Two-factor authentication disabled for account {UserId}.", user.Id);
        return true;
    }

    private static string FormatKey(string key)
    {
        var builder = new StringBuilder();
        for (var index = 0; index < key.Length; index += 4)
        {
            if (index > 0) builder.Append(' ');
            builder.Append(key.AsSpan(index, Math.Min(4, key.Length - index)));
        }
        return builder.ToString().ToLowerInvariant();
    }
}
