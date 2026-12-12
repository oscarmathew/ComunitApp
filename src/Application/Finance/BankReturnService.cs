using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;

namespace ComunitApp.Application.Finance;

public sealed record DebitKey(Guid Community, Guid Batch, Guid Row);
public sealed record ReturnInput(Guid RequestId, Guid Allocation, string Reason, Guid? Fee, bool AcknowledgeDuplicate);
public sealed record ReturnOption(Guid Allocation, string PropertyName, string PayerName, DateOnly DueDate,
    string? Reference, DateOnly PaidOn, string Description);
public sealed record FeeOption(Guid Id, string Description, DateOnly Date, string Amount);
public sealed record ReturnEntry(Guid Id, string PropertyName, string PayerName, DateOnly DueDate, string? Reference,
    DateOnly PaidOn, string Reason, string? FeeDescription, string? FeeAmount, string? Cancellation);
public sealed record ReturnReview(IReadOnlyList<ReturnOption> Options, IReadOnlyList<FeeOption> Fees,
    IReadOnlyList<ReturnEntry> History, bool Duplicate, bool MoreOptions, bool MoreFees);
public sealed record OutstandingReceipt(Guid Id, Guid Property, string Kind, string PropertyName, string PayerName,
    DateOnly DueDate, string? Reference, string Amount, string Remaining, bool Returned, bool Overdue);

public interface IBankReturnRepository
{
    Task<Outcome<ReturnReview>> ReviewAsync(DebitKey key, Guid actor, PageQuery page, CancellationToken ct);
    Task<Outcome<Guid>> RegisterAsync(DebitKey key, Guid actor, ReturnInput input, CancellationToken ct);
    Task<Outcome<Guid>> CancelAsync(DebitKey key, Guid actor, Guid id, string reason, CancellationToken ct);
    Task<Outcome<PageWindow<OutstandingReceipt>>> OutstandingAsync(Guid community, Guid actor, PageQuery page, CancellationToken ct);
}

public sealed class BankReturnService(ICurrentAccount current, IBankReturnRepository repository) : BaseLogic(current)
{
    public Task<Outcome<ReturnReview>> ReviewAsync(DebitKey key, PageQuery page, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<ReturnReview>.Fail(Failure.Unauthorized));
        var error = Validation.Check<ReturnReview, PageQuery>(new PageQueryValidator(), page);
        return error is null ? repository.ReviewAsync(key, actor, page, ct) : Task.FromResult(error);
    }

    public Task<Outcome<Guid>> RegisterAsync(DebitKey key, ReturnInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<Guid>.Fail(Failure.Unauthorized));
        if (input.RequestId == Guid.Empty || input.Allocation == Guid.Empty || input.Fee == Guid.Empty ||
            string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000)
            return Task.FromResult(Outcome<Guid>.Invalid("return", "bankReturn.invalid"));
        return repository.RegisterAsync(key, actor, input with { Reason = input.Reason.Trim() }, ct);
    }

    public Task<Outcome<Guid>> CancelAsync(DebitKey key, Guid id, ReversalInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<Guid>.Fail(Failure.Unauthorized));
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000)
            return Task.FromResult(Outcome<Guid>.Invalid("reason", "bankReturn.reason.invalid"));
        return repository.CancelAsync(key, actor, id, input.Reason.Trim(), ct);
    }

    public Task<Outcome<PageWindow<OutstandingReceipt>>> OutstandingAsync(Guid community, PageQuery page, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<PageWindow<OutstandingReceipt>>.Fail(Failure.Unauthorized));
        var error = Validation.Check<PageWindow<OutstandingReceipt>, PageQuery>(new PageQueryValidator(), page);
        return error is null ? repository.OutstandingAsync(community, actor, page, ct) : Task.FromResult(error);
    }
}
