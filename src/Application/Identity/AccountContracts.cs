namespace ComunitApp.Application.Identity;

public sealed record Account(Guid Id, bool IsGlobalAdministrator);
public interface ICurrentAccount
{
    Task<Account?> GetAsync(CancellationToken cancellationToken);
    bool IsAuthenticated { get; }
    Guid? UserId { get; }
}
public enum SignInStatus { Failed, Succeeded, TwoFactorRequired }
public sealed record LoginResult(bool TwoFactorRequired);
public interface IAccountSessions
{
    Task<SignInStatus> SignInAsync(string email, string password, CancellationToken cancellationToken);
    Task<bool> SignInWithSecondFactorAsync(string code, bool isRecoveryCode, CancellationToken cancellationToken);
    Task SignOutAsync(CancellationToken cancellationToken);
}
