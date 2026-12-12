using ComunitApp.Application.Common;

namespace ComunitApp.Application.Identity;

public sealed class SessionService(IAccountSessions sessions)
{
    public async Task<Outcome<LoginResult>> LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        var invalid = Validation.Check<LoginResult, LoginInput>(new LoginInputValidator(), new(email, password));
        if (invalid is not null) return invalid;
        return await sessions.SignInAsync(email.Trim(), password, cancellationToken) switch
        {
            SignInStatus.Succeeded => Outcome<LoginResult>.Success(new(false)),
            SignInStatus.TwoFactorRequired => Outcome<LoginResult>.Success(new(true)),
            _ => Outcome<LoginResult>.Fail(Failure.Unauthorized),
        };
    }

    public async Task<Outcome<bool>> CompleteTwoFactorAsync(string? code, string? recoveryCode, CancellationToken cancellationToken)
    {
        var useRecovery = !string.IsNullOrWhiteSpace(recoveryCode);
        var normalized = useRecovery ? TwoFactorCodes.NormalizeRecovery(recoveryCode) : TwoFactorCodes.NormalizeTotp(code);
        if (normalized is null) return Outcome<bool>.Invalid("code", "twoFactor.code.invalid");
        return await sessions.SignInWithSecondFactorAsync(normalized, useRecovery, cancellationToken)
            ? Outcome<bool>.Success(true) : Outcome<bool>.Fail(Failure.Unauthorized);
    }

    public Task LogoutAsync(CancellationToken cancellationToken) => sessions.SignOutAsync(cancellationToken);
}
