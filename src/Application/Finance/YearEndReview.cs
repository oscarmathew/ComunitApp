using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;

namespace ComunitApp.Application.Finance;

public sealed record YearEndAccount(Guid Id, string Name, int Movements, int Pending, int Errors,
    int UndatedErrors, string? ConfirmedBalance, int? BalanceRevision);
public sealed record YearEndTotals(string Expenses, string Payable, string Issued, string Receivable, string? PriorAdjustments = null, string? OtherIncome = null);
public sealed record YearEndClosure(string Agreement, Guid Actor, DateTimeOffset RecordedAt);
public sealed record CloseYear(Guid RequestId, string Fingerprint, string Agreement, bool CoverageConfirmed);
public sealed record YearEndReview(DateOnly Start, DateOnly End, DateOnly Today, int LatestVersion,
    int? ApprovedVersion, IReadOnlyList<YearEndAccount> Accounts, YearEndTotals Totals,
    string Fingerprint, YearEndClosure? Closure)
{
    public bool CanClose => Closure is null && End < Today && ApprovedVersion == LatestVersion &&
        Accounts.All(a => a.Pending == 0 && a.Errors == 0 && a.UndatedErrors == 0);
}

public interface IYearEndRepository
{
    Task<YearEndReview?> ReviewAsync(Guid community, Guid actor, DateOnly start, CancellationToken ct);
    Task<Outcome<YearEndReview>> CloseAsync(Guid community, Guid actor, DateOnly start, CloseYear input, CancellationToken ct);
}

public sealed class YearEndService(ICurrentAccount account, IYearEndRepository repository) : BaseLogic(account)
{
    public async Task<Outcome<YearEndReview>> ReviewAsync(Guid community, DateOnly start, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<YearEndReview>.Fail(Failure.Unauthorized);
        var review = await repository.ReviewAsync(community, actor, start, ct);
        return review is null ? Outcome<YearEndReview>.Fail(Failure.NotFound) : Outcome<YearEndReview>.Success(review);
    }

    public Task<Outcome<YearEndReview>> CloseAsync(Guid community, DateOnly start, CloseYear input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<YearEndReview>.Fail(Failure.Unauthorized));
        if (!input.CoverageConfirmed || input.RequestId == Guid.Empty || input.Fingerprint is not { Length: 64 } ||
            string.IsNullOrWhiteSpace(input.Agreement) || input.Agreement.Length > 500)
            return Task.FromResult(Outcome<YearEndReview>.Invalid("closure", "yearEnd.invalid"));
        return repository.CloseAsync(community, actor, start, input with { Agreement = input.Agreement.Trim() }, ct);
    }
}
