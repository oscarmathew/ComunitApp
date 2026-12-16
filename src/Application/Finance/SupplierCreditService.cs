using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Application.Finance;

public sealed record SupplierCreditInput(Guid RequestId, int Revision, Guid Expense, string Amount,
    string Available, bool PriorYear, string Reason, bool AcknowledgeDuplicate = false);
public sealed record CreditTarget(Guid Id, string Description, DateOnly Date, string Category, string Available, bool PriorYear);
public sealed record SupplierCreditEntry(Guid Id, Guid Expense, Guid Batch, Guid Row, DateOnly Date, string Description, string Amount, bool PriorYear,
    string Reason, DateTimeOffset RecordedAt, string? Reversal, DateTimeOffset? ReversedAt);
public sealed record SupplierCreditReview(string Available, int Revision, bool Duplicate, PageWindow<CreditTarget> Options,
    IReadOnlyList<SupplierCreditEntry> History);

public interface ISupplierCreditRepository
{
    Task<Outcome<SupplierCreditReview>> ReviewAsync(StatementCredit key, Guid actor, PageQuery page, CancellationToken ct);
    Task<Outcome<Guid>> RecordAsync(StatementCredit key, Guid actor, SupplierCreditInput input, CancellationToken ct);
    Task<Outcome<Guid>> ReverseAsync(StatementCredit key, Guid actor, Guid id, string reason, CancellationToken ct);
}

public sealed class SupplierCreditService(ICurrentAccount current, ISupplierCreditRepository repository) : BaseLogic(current)
{
    public Task<Outcome<SupplierCreditReview>> ReviewAsync(StatementCredit key, PageQuery page, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<SupplierCreditReview>.Fail(Failure.Unauthorized));
        var error = Validation.Check<SupplierCreditReview, PageQuery>(new PageQueryValidator(), page);
        return error is null ? repository.ReviewAsync(key, actor, page, ct) : Task.FromResult(error);
    }

    public Task<Outcome<Guid>> RecordAsync(StatementCredit key, SupplierCreditInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<Guid>.Fail(Failure.Unauthorized));
        if (input.RequestId == Guid.Empty || input.Expense == Guid.Empty || input.Revision < 0 ||
            !EuroMoney.TryParse(input.Amount, out var amount) || !EuroMoney.TryParse(input.Available, out var available) ||
            amount > available || string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000)
            return Task.FromResult(Outcome<Guid>.Invalid("credit", "supplierCredit.invalid"));
        return repository.RecordAsync(key, actor, input with { Amount = EuroMoney.Text(amount), Reason = input.Reason.Trim() }, ct);
    }

    public Task<Outcome<Guid>> ReverseAsync(StatementCredit key, Guid id, ReversalInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<Guid>.Fail(Failure.Unauthorized));
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000)
            return Task.FromResult(Outcome<Guid>.Invalid("reason", "supplierCredit.reason.invalid"));
        return repository.ReverseAsync(key, actor, id, input.Reason.Trim(), ct);
    }
}
