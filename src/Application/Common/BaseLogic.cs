using ComunitApp.Application.Identity;

namespace ComunitApp.Application.Common;

public abstract class BaseLogic(ICurrentAccount currentAccount)
{
    protected Guid? CurrentUserId => currentAccount.UserId;
    protected bool IsAuthenticated => currentAccount.IsAuthenticated;
    protected Task<Account?> GetAccountAsync(CancellationToken cancellationToken) =>
        currentAccount.GetAsync(cancellationToken);
}
