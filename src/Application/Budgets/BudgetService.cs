using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Application.Communities;
using ComunitApp.Domain.Budgets;

namespace ComunitApp.Application.Budgets;

public sealed record BudgetLineInput(Guid Id, string Amount);
public sealed record BudgetLine(Guid Id, string Name, string Amount);
public sealed record DraftBudget(DateOnly End, int ExpectedVersion, string? ReserveRate, IReadOnlyList<BudgetLineInput> Lines);
public sealed record ApproveBudget(int ExpectedVersion, DateOnly MeetingDate, DateOnly EffectiveFrom, string Agreement, string? Reason);
public sealed record BudgetEntry(DateOnly Start, DateOnly End, int Version, bool Approved, string? ReserveRate,
    DateOnly? MeetingDate, DateOnly? EffectiveFrom, string? Agreement, string? Reason, DateTimeOffset RecordedAt, Guid Actor);
public sealed record BudgetDetails(BudgetEntry Entry, IReadOnlyList<BudgetLine> Lines);
public interface IBudgetRepository
{
    Task<List<BudgetEntry>> ListAsync(Guid community, Guid actor, CancellationToken ct);
    Task<BudgetDetails?> ReadAsync(Guid community, DateOnly start, int version, Guid actor, CancellationToken ct);
    Task<Outcome<int>> SaveAsync(Guid community, DateOnly start, DraftBudget draft, Guid actor, CancellationToken ct);
    Task<Outcome<int>> ApproveAsync(Guid community, DateOnly start, ApproveBudget approval, Guid actor, CancellationToken ct);
}

public sealed class BudgetService(ICurrentAccount account, ICommunityAccessPolicy policy, IBudgetRepository repository) : BaseLogic(account)
{
    private async Task<Outcome<T>> WithinCommunity<T>(Guid community, Func<Guid, Task<Outcome<T>>> action, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<T>.Fail(Failure.Unauthorized);
        if (!await policy.CanAdministerAsync(community, ct)) return Outcome<T>.Fail(Failure.NotFound);
        return await action(actor);
    }

    public Task<Outcome<List<BudgetEntry>>> ListAsync(Guid community, CancellationToken ct) =>
        WithinCommunity(community, async actor => Outcome<List<BudgetEntry>>.Success(await repository.ListAsync(community, actor, ct)), ct);

    public Task<Outcome<BudgetDetails>> ReadAsync(Guid community, DateOnly start, int version, CancellationToken ct) =>
        WithinCommunity(community, async actor => await repository.ReadAsync(community, start, version, actor, ct) is { } details
            ? Outcome<BudgetDetails>.Success(details) : Outcome<BudgetDetails>.Fail(Failure.NotFound), ct);

    public Task<Outcome<int>> SaveAsync(Guid community, DateOnly start, DraftBudget draft, CancellationToken ct) =>
        WithinCommunity(community, actor =>
        {
            if (!BudgetTerms.ValidPeriod(start, draft.End) || draft.ExpectedVersion is < 0 or int.MaxValue ||
                !BudgetTerms.ValidReserve(draft.ReserveRate) || draft.Lines is not { Count: > 0 } ||
                draft.Lines.Any(line => line is null || line.Id == Guid.Empty || !BudgetTerms.ValidAmount(line.Amount)) ||
                draft.Lines.Select(line => line.Id).Distinct().Count() != draft.Lines.Count)
                return Task.FromResult(Outcome<int>.Invalid("draft", "budget.draft.invalid"));
            return repository.SaveAsync(community, start, draft, actor, ct);
        }, ct);

    public Task<Outcome<int>> ApproveAsync(Guid community, DateOnly start, ApproveBudget approval, CancellationToken ct) =>
        WithinCommunity(community, actor =>
        {
            if (approval.ExpectedVersion is < 1 or int.MaxValue || approval.MeetingDate == default || approval.EffectiveFrom < start ||
                start.Year >= 9999 || approval.EffectiveFrom >= start.AddYears(1) ||
                string.IsNullOrWhiteSpace(approval.Agreement) || approval.Agreement.Trim().Length > 500 || approval.Reason?.Trim().Length > 1000)
                return Task.FromResult(Outcome<int>.Invalid("agreement", "budget.agreement.invalid"));
            return repository.ApproveAsync(community, start, approval, actor, ct);
        }, ct);
}
