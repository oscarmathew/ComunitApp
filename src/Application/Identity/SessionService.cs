using ComunitApp.Application.Common;

namespace ComunitApp.Application.Identity;

public sealed class SessionService(IAccountSessions sessions)
{
    public async Task<Outcome<bool>> LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > 256 ||
            string.IsNullOrEmpty(password) || password.Length > 1024)
            return Outcome<bool>.Fail(Failure.Invalid);
        return await sessions.SignInAsync(email.Trim(), password, cancellationToken)
            ? Outcome<bool>.Success(true) : Outcome<bool>.Fail(Failure.Unauthorized);
    }

    public Task LogoutAsync(CancellationToken cancellationToken) => sessions.SignOutAsync(cancellationToken);
}
