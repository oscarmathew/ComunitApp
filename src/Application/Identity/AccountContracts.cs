namespace ComunitApp.Application.Identity;

public sealed record Account(Guid Id, bool IsGlobalAdministrator);
public interface ICurrentAccount
{
    Task<Account?> GetAsync(CancellationToken cancellationToken);
    bool IsAuthenticated { get; }
    Guid? UserId { get; }
}
public interface IAccountSessions
{
    Task<bool> SignInAsync(string email, string password, CancellationToken cancellationToken);
    Task SignOutAsync(CancellationToken cancellationToken);
}
