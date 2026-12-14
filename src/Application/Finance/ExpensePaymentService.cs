using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Application.Finance;

public sealed record ExpensePaymentLine(Guid Expense, string Amount, string Remaining);
public sealed record ExpensePaymentInput(Guid RequestId, int Revision, ExpensePaymentLine[] Lines, bool AcknowledgeDuplicate);
public sealed record ExpenseOption(Guid Id, string Description, DateOnly Date, string Category, string Remaining);
public sealed record ExpensePaymentEntry(Guid Id, Guid Expense, Guid Debit, Guid Batch, string Description, string Amount, DateOnly Date,
    string Account, DateTimeOffset RecordedAt, string? Reason, DateTimeOffset? ReversedAt);
public sealed record ExpensePaymentReview(string Available, int Revision, bool Duplicate, Guid? LinkedExpense,
    PageWindow<ExpenseOption> Options, IReadOnlyList<ExpensePaymentEntry> History);

public interface IExpensePaymentRepository
{
    Task<Outcome<ExpensePaymentReview>> ReadAsync(DebitKey key, Guid actor, PageQuery page, CancellationToken ct);
    Task<Outcome<Guid>> PayAsync(DebitKey key, Guid actor, ExpensePaymentInput input, CancellationToken ct);
    Task<Outcome<Guid>> ReverseAsync(DebitKey key, Guid actor, Guid payment, string reason, CancellationToken ct);
}

public sealed class ExpensePaymentService(ICurrentAccount current, IExpensePaymentRepository repository) : BaseLogic(current)
{
    public Task<Outcome<ExpensePaymentReview>> ReadAsync(DebitKey key, PageQuery page, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<ExpensePaymentReview>.Fail(Failure.Unauthorized));
        var error = Validation.Check<ExpensePaymentReview, PageQuery>(new PageQueryValidator(), page);
        return error is null ? repository.ReadAsync(key, actor, page, ct) : Task.FromResult(error);
    }

    public Task<Outcome<Guid>> PayAsync(DebitKey key, ExpensePaymentInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<Guid>.Fail(Failure.Unauthorized));
        if (input.RequestId == Guid.Empty || input.Revision < 0 || input.Lines is not { Length: > 0 and <= 500 } ||
            input.Lines.Any(l => l is null || l.Expense == Guid.Empty || !EuroMoney.TryParse(l.Amount, out _) ||
                !EuroMoney.TryParse(l.Remaining, out _)) ||
            input.Lines.DistinctBy(l => l.Expense).Count() != input.Lines.Length)
            return Task.FromResult(Outcome<Guid>.Invalid("lines", "expensePayment.invalid"));
        return repository.PayAsync(key, actor, input, ct);
    }

    public Task<Outcome<Guid>> ReverseAsync(DebitKey key, Guid payment, ReversalInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<Guid>.Fail(Failure.Unauthorized));
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000)
            return Task.FromResult(Outcome<Guid>.Invalid("reason", "expensePayment.reason.invalid"));
        return repository.ReverseAsync(key, actor, payment, input.Reason.Trim(), ct);
    }
}
