using ComunitApp.Application.Common;

namespace ComunitApp.Application.Identity;

public sealed record TwoFactorStatus(bool Enabled, int RecoveryCodesLeft, bool Required);
public sealed record AuthenticatorSetup(string SharedKey, string AuthenticatorUri);
public sealed record RecoveryCodes(IReadOnlyList<string> Codes);

public interface ITwoFactorAccounts
{
    Task<TwoFactorStatus?> GetStatusAsync(Guid userId, CancellationToken cancellationToken);
    Task<AuthenticatorSetup?> ResetAuthenticatorAsync(Guid userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<string>?> EnableAsync(Guid userId, string code, CancellationToken cancellationToken);
    Task<IReadOnlyList<string>?> RegenerateRecoveryCodesAsync(Guid userId, string code, CancellationToken cancellationToken);
    Task<bool> DisableAsync(Guid userId, string password, CancellationToken cancellationToken);
}

public static class TwoFactorCodes
{
    public static string? NormalizeTotp(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length > 32) return null;
        var digits = code.Replace(" ", string.Empty).Replace("-", string.Empty);
        return digits.Length == 6 && digits.All(char.IsAsciiDigit) ? digits : null;
    }

    public static string? NormalizeRecovery(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var value = code.Replace(" ", string.Empty);
        return value.Length is > 0 and <= 32 && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') ? value : null;
    }
}

public sealed class TwoFactorService(ICurrentAccount current, ITwoFactorAccounts accounts)
{
    public async Task<Outcome<TwoFactorStatus>> StatusAsync(CancellationToken cancellationToken)
    {
        if (current.UserId is not { } userId) return Outcome<TwoFactorStatus>.Fail(Failure.Unauthorized);
        var status = await accounts.GetStatusAsync(userId, cancellationToken);
        return status is null ? Outcome<TwoFactorStatus>.Fail(Failure.Unauthorized) : Outcome<TwoFactorStatus>.Success(status);
    }

    public async Task<Outcome<AuthenticatorSetup>> BeginSetupAsync(CancellationToken cancellationToken)
    {
        if (current.UserId is not { } userId) return Outcome<AuthenticatorSetup>.Fail(Failure.Unauthorized);
        var status = await accounts.GetStatusAsync(userId, cancellationToken);
        if (status is null) return Outcome<AuthenticatorSetup>.Fail(Failure.Unauthorized);
        if (status.Enabled) return Outcome<AuthenticatorSetup>.Fail(Failure.Conflict);
        var setup = await accounts.ResetAuthenticatorAsync(userId, cancellationToken);
        return setup is null ? Outcome<AuthenticatorSetup>.Fail(Failure.Unauthorized) : Outcome<AuthenticatorSetup>.Success(setup);
    }

    public async Task<Outcome<RecoveryCodes>> EnableAsync(string? code, CancellationToken cancellationToken)
    {
        if (current.UserId is not { } userId) return Outcome<RecoveryCodes>.Fail(Failure.Unauthorized);
        var normalized = TwoFactorCodes.NormalizeTotp(code);
        if (normalized is null) return Outcome<RecoveryCodes>.Invalid("code", "twoFactor.code.invalid");
        var status = await accounts.GetStatusAsync(userId, cancellationToken);
        if (status is null) return Outcome<RecoveryCodes>.Fail(Failure.Unauthorized);
        if (status.Enabled) return Outcome<RecoveryCodes>.Fail(Failure.Conflict);
        var codes = await accounts.EnableAsync(userId, normalized, cancellationToken);
        return codes is null ? Outcome<RecoveryCodes>.Invalid("code", "twoFactor.code.invalid") : Outcome<RecoveryCodes>.Success(new(codes));
    }

    public async Task<Outcome<RecoveryCodes>> RegenerateRecoveryCodesAsync(string? code, CancellationToken cancellationToken)
    {
        if (current.UserId is not { } userId) return Outcome<RecoveryCodes>.Fail(Failure.Unauthorized);
        var normalized = TwoFactorCodes.NormalizeTotp(code);
        if (normalized is null) return Outcome<RecoveryCodes>.Invalid("code", "twoFactor.code.invalid");
        var status = await accounts.GetStatusAsync(userId, cancellationToken);
        if (status is null) return Outcome<RecoveryCodes>.Fail(Failure.Unauthorized);
        if (!status.Enabled) return Outcome<RecoveryCodes>.Fail(Failure.Conflict);
        var codes = await accounts.RegenerateRecoveryCodesAsync(userId, normalized, cancellationToken);
        return codes is null ? Outcome<RecoveryCodes>.Invalid("code", "twoFactor.code.invalid") : Outcome<RecoveryCodes>.Success(new(codes));
    }

    public async Task<Outcome<bool>> DisableAsync(string? password, CancellationToken cancellationToken)
    {
        if (current.UserId is not { } userId) return Outcome<bool>.Fail(Failure.Unauthorized);
        if (string.IsNullOrEmpty(password) || password.Length > 1024) return Outcome<bool>.Invalid("password", "twoFactor.password.invalid");
        var status = await accounts.GetStatusAsync(userId, cancellationToken);
        if (status is null) return Outcome<bool>.Fail(Failure.Unauthorized);
        if (status.Required) return Outcome<bool>.Fail(Failure.Forbidden);
        if (!status.Enabled) return Outcome<bool>.Success(true);
        return await accounts.DisableAsync(userId, password, cancellationToken)
            ? Outcome<bool>.Success(true) : Outcome<bool>.Invalid("password", "twoFactor.password.invalid");
    }
}
