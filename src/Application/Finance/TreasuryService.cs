using ComunitApp.Domain.Expenses;
using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;

namespace ComunitApp.Application.Finance;

public sealed record ConfirmClosing(DateOnly Date, string Amount, int ExpectedRevision);
public sealed record TreasuryAccount(Guid Id, string Name, DateTimeOffset? ImportedAt, DateOnly? LastMovement,
    string Collected, string Paid, string Returned, string Net, int Pending, int Errors,
    DateOnly? ClosingDate, string? Balance, int Revision, string OtherIncome = "0.00");

public interface ITreasuryRepository
{
    Task<Outcome<int>> ConfirmAsync(Guid community, Guid account, Guid actor, DateOnly date, decimal amount,
        int expectedRevision, CancellationToken ct);
    Task<Outcome<PageWindow<TreasuryAccount>>> ListAsync(Guid community, Guid actor, PageQuery page, CancellationToken ct);
}

public sealed class TreasuryService(ICurrentAccount current, ITreasuryRepository repository) : BaseLogic(current)
{
    public Task<Outcome<int>> ConfirmAsync(Guid community, Guid account, ConfirmClosing input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<int>.Fail(Failure.Unauthorized));
        if (account == Guid.Empty || input.Date == default || input.Date == DateOnly.MaxValue ||
            input.ExpectedRevision is < 0 or int.MaxValue || !EuroMoney.TryParse(input.Amount, out var amount, signed: true))
            return Task.FromResult(Outcome<int>.Invalid("closing", "treasury.closing.invalid"));
        return repository.ConfirmAsync(community, account, actor, input.Date, amount, input.ExpectedRevision, ct);
    }

    public Task<Outcome<PageWindow<TreasuryAccount>>> ListAsync(Guid community, PageQuery page, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Task.FromResult(Outcome<PageWindow<TreasuryAccount>>.Fail(Failure.Unauthorized));
        var error = Validation.Check<PageWindow<TreasuryAccount>, PageQuery>(new PageQueryValidator(), page);
        return error is null ? repository.ListAsync(community, actor, page, ct) : Task.FromResult(error);
    }
}
