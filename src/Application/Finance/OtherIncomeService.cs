using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Application.Finance;

public sealed record OtherIncomeInput(Guid RequestId, int Revision, string Amount, string Available, string Reason,
    bool Confirmed, bool AcknowledgeDuplicate = false);
public sealed record OtherIncomeEntry(Guid Id, string Amount, string Reason, Guid Actor, DateTimeOffset RecordedAt,
    string? Reversal, Guid? ReversedBy, DateTimeOffset? ReversedAt, string? ActorName = null, string? ReversedByName = null);
public sealed record OtherIncomeReview(string Available, int Revision, bool Duplicate, IReadOnlyList<OtherIncomeEntry> History);

public interface IOtherIncomeRepository
{
    Task<Outcome<OtherIncomeReview>> ReviewAsync(StatementCredit key, Guid actor, CancellationToken ct);
    Task<Outcome<Guid>> RecordAsync(StatementCredit key, Guid actor, OtherIncomeInput input, CancellationToken ct);
    Task<Outcome<Guid>> ReverseAsync(StatementCredit key, Guid actor, Guid id, string reason, CancellationToken ct);
}

public sealed class OtherIncomeService(ICurrentAccount current, IOtherIncomeRepository repository) : BaseLogic(current)
{
    public Task<Outcome<OtherIncomeReview>> ReviewAsync(StatementCredit key, CancellationToken ct) =>
        CurrentUserId is Guid actor ? repository.ReviewAsync(key, actor, ct)
            : Task.FromResult(Outcome<OtherIncomeReview>.Fail(Failure.Unauthorized));

    public Task<Outcome<Guid>> RecordAsync(StatementCredit key, OtherIncomeInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<Guid>.Fail(Failure.Unauthorized));
        if (!input.Confirmed || input.RequestId == Guid.Empty || input.Revision < 0 ||
            !EuroMoney.TryParse(input.Amount, out var amount) || !EuroMoney.TryParse(input.Available, out var available) ||
            amount > available || string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000)
            return Task.FromResult(Outcome<Guid>.Invalid("income", "otherIncome.invalid"));
        return repository.RecordAsync(key, actor, input with
            { Amount = EuroMoney.Text(amount), Available = EuroMoney.Text(available), Reason = input.Reason.Trim() }, ct);
    }

    public Task<Outcome<Guid>> ReverseAsync(StatementCredit key, Guid id, ReversalInput input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<Guid>.Fail(Failure.Unauthorized));
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000)
            return Task.FromResult(Outcome<Guid>.Invalid("reason", "otherIncome.reason.invalid"));
        return repository.ReverseAsync(key, actor, id, input.Reason.Trim(), ct);
    }
}
