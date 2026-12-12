using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Application.Finance;

public sealed record StatementCredit(Guid Community, Guid Batch, Guid Row);
public sealed record ReceiptCandidate(Guid Id, Guid PropertyId, string Kind, int Version,
    string PropertyName, string PayerName, DateOnly DueDate, string Amount, string? Reference, string Remaining);
public sealed record PaymentLine(Guid Id, Guid PropertyId, string Kind, int Version, string Amount, string Remaining);
public sealed record PaymentInput(Guid RequestId, int Revision, PaymentLine[] Lines, bool AcknowledgeDuplicate = false);
public sealed record ReversalInput(string Reason);
public sealed record PaymentHistory(Guid Id, string PropertyName, string PayerName, DateOnly DueDate,
    string? Reference, string Amount, DateTimeOffset RecordedAt, string? Reason, DateTimeOffset? ReversedAt, string? ReturnReason);
public sealed record CreditReview(IReadOnlyList<ReceiptCandidate> Items, int Page, int PageSize, bool HasNext,
    string Available, int Revision, IReadOnlyList<PaymentHistory> History, bool PossibleDuplicate);

public interface ICollectionRepository
{
    Task<Outcome<CreditReview>> CandidatesAsync(StatementCredit credit, Guid actor, PageQuery page, CancellationToken ct);
    Task<Outcome<Guid>> AllocateAsync(StatementCredit credit, Guid actor, PaymentInput input, CancellationToken ct);
    Task<Outcome<Guid>> ReverseAsync(StatementCredit credit, Guid actor, Guid allocation, string reason, CancellationToken ct);
}

public sealed class CollectionService(ICurrentAccount current, ICollectionRepository repository) : BaseLogic(current)
{
    public Task<Outcome<CreditReview>> CandidatesAsync(StatementCredit credit, PageQuery page, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor)
            return Task.FromResult(Outcome<CreditReview>.Fail(Failure.Unauthorized));
        var invalid = Validation.Check<CreditReview, PageQuery>(new PageQueryValidator(), page);
        return invalid is null ? repository.CandidatesAsync(credit, actor, page, ct) : Task.FromResult(invalid);
    }

    public Task<Outcome<Guid>> AllocateAsync(StatementCredit credit, PaymentInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<Guid>.Fail(Failure.Unauthorized));
        if (input.RequestId == Guid.Empty || input.Revision < 0 || input.Lines is not { Length: > 0 and <= 500 } ||
            input.Lines.Any(l => l is null || l.Id == Guid.Empty || l.PropertyId == Guid.Empty || l.Version < 1 ||
                l.Kind is not ("Ordinary" or "Assessment") || !EuroMoney.TryParse(l.Amount, out _) ||
                !EuroMoney.TryParse(l.Remaining, out _)) ||
            input.Lines.DistinctBy(l => (l.Kind, l.PropertyId, l.Id)).Count() != input.Lines.Length)
            return Task.FromResult(Outcome<Guid>.Invalid("lines", "collection.invalid"));
        return repository.AllocateAsync(credit, actor, input, ct);
    }

    public Task<Outcome<Guid>> ReverseAsync(StatementCredit credit, Guid allocation, ReversalInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<Guid>.Fail(Failure.Unauthorized));
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000)
            return Task.FromResult(Outcome<Guid>.Invalid("reason", "collection.reason.invalid"));
        return repository.ReverseAsync(credit, actor, allocation, input.Reason.Trim(), ct);
    }
}
