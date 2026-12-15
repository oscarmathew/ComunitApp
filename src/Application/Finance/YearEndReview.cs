using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;

namespace ComunitApp.Application.Finance;

public sealed record YearEndAccount(Guid Id, string Name, int Movements, int Pending, int Errors,
    int UndatedErrors, string? ConfirmedBalance, int? BalanceRevision);
public sealed record YearEndReview(DateOnly Start, DateOnly End, DateOnly Today, int LatestVersion,
    int? ApprovedVersion, IReadOnlyList<YearEndAccount> Accounts);

public interface IYearEndRepository
{
    Task<YearEndReview?> ReviewAsync(Guid community, Guid actor, DateOnly start, CancellationToken ct);
}

public sealed class YearEndService(ICurrentAccount account, IYearEndRepository repository) : BaseLogic(account)
{
    public async Task<Outcome<YearEndReview>> ReviewAsync(Guid community, DateOnly start, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<YearEndReview>.Fail(Failure.Unauthorized);
        var review = await repository.ReviewAsync(community, actor, start, ct);
        return review is null ? Outcome<YearEndReview>.Fail(Failure.NotFound) : Outcome<YearEndReview>.Success(review);
    }
}
