using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;

namespace ComunitApp.Application.Finance;

public sealed record ReceiptAccountInput(Guid RequestId, int Version, Guid AccountId, string Reason, bool Confirmed);
public sealed record ReceiptAccountOption(Guid Id, string Name);

/// <summary>An unpaid ordinary quota whose collection account differs from the current SEPA creditor account.</summary>
/// <param name="Version">Current account version: 0 is the account it was issued with.</param>
/// <param name="Blocker">"batch" while a SEPA batch reserves it, "paid" with payments or returns to review first.</param>
public sealed record ReceiptAccountMismatch(Guid Id, Guid Property, string PropertyName, string PayerName, DateOnly DueDate,
    string Amount, string Remaining, Guid AccountId, string AccountName, int Version, string? Blocker);

public sealed record ReceiptAccountReview(Guid? ProfileAccountId, IReadOnlyList<ReceiptAccountOption> Accounts,
    IReadOnlyList<ReceiptAccountMismatch> Items, bool Truncated);

/// <summary>Version 0 is the account set by the dues settings at issue; later versions are manual moves.</summary>
public sealed record ReceiptAccountRevision(int Version, Guid AccountId, string AccountName, Guid? PreviousAccountId,
    string? PreviousAccountName, string? Reason, Guid Actor, string? ActorName, DateTimeOffset RecordedAt);

public interface IReceiptAccountRepository
{
    Task<ReceiptAccountReview?> PendingAsync(Guid community, Guid actor, CancellationToken ct);
    Task<IReadOnlyList<ReceiptAccountRevision>?> HistoryAsync(Guid community, Guid id, Guid actor, CancellationToken ct);
    Task<Outcome<int>> ChangeAsync(Guid community, Guid id, Guid actor, ReceiptAccountInput input, CancellationToken ct);
}

public sealed class ReceiptAccountService(ICurrentAccount current, IReceiptAccountRepository repository) : BaseLogic(current)
{
    public const int Limit = 500;

    public async Task<Outcome<ReceiptAccountReview>> PendingAsync(Guid community, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<ReceiptAccountReview>.Fail(Failure.Unauthorized);
        var review = await repository.PendingAsync(community, actor, ct);
        return review is null ? Outcome<ReceiptAccountReview>.Fail(Failure.NotFound) : Outcome<ReceiptAccountReview>.Success(review);
    }

    public async Task<Outcome<IReadOnlyList<ReceiptAccountRevision>>> HistoryAsync(Guid community, Guid id, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<IReadOnlyList<ReceiptAccountRevision>>.Fail(Failure.Unauthorized);
        var history = await repository.HistoryAsync(community, id, actor, ct);
        return history is null
            ? Outcome<IReadOnlyList<ReceiptAccountRevision>>.Fail(Failure.NotFound)
            : Outcome<IReadOnlyList<ReceiptAccountRevision>>.Success(history);
    }

    public Task<Outcome<int>> ChangeAsync(Guid community, Guid id, ReceiptAccountInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<int>.Fail(Failure.Unauthorized));
        if (input.RequestId == Guid.Empty || input.Version is < 0 or int.MaxValue)
            return Task.FromResult(Outcome<int>.Invalid("version", "receipt.account.invalid"));
        if (input.AccountId == Guid.Empty)
            return Task.FromResult(Outcome<int>.Invalid("accountId", "receipt.account.target.invalid"));
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length > 1000)
            return Task.FromResult(Outcome<int>.Invalid("reason", "receipt.account.reason.invalid"));
        if (!input.Confirmed)
            return Task.FromResult(Outcome<int>.Invalid("confirmed", "receipt.account.confirmation.required"));
        return repository.ChangeAsync(community, id, actor, input with { Reason = input.Reason.Trim() }, ct);
    }
}
