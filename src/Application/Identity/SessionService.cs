using ComunitApp.Application.Common;

namespace ComunitApp.Application.Identity;

public sealed class SessionService(IAccountSessions sessions)
{
    public async Task<Outcome<bool>> LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        var invalid = Validation.Check<bool, LoginInput>(new LoginInputValidator(), new(email, password));
        if (invalid is not null) return invalid;
        return await sessions.SignInAsync(email.Trim(), password, cancellationToken)
            ? Outcome<bool>.Success(true) : Outcome<bool>.Fail(Failure.Unauthorized);
    }

    public Task LogoutAsync(CancellationToken cancellationToken) => sessions.SignOutAsync(cancellationToken);
}
