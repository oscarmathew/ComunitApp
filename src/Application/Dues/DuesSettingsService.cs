using ComunitApp.Application.Budgets;
using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;

namespace ComunitApp.Application.Dues;

public sealed record DuesSettings(int Revision, Guid? CollectionAccountId, Guid? ReserveAccountId, IReadOnlyList<CategoryRule> Rules);
public sealed record SaveDuesSettings(int ExpectedRevision, DuesPreviewInput Preview);

public interface IDuesSettingsRepository
{
    Task<DuesSettings> ReadAsync(Guid community, DateOnly start, int version, Guid actor, CancellationToken ct);
    Task<Outcome<int>> AppendAsync(Guid community, SaveDuesSettings request, Guid actor, CancellationToken ct);
}

public sealed class DuesSettingsService(ICurrentAccount account, BudgetService budgets, DuesPreviewService previews,
    IDuesSettingsRepository settings) : BaseLogic(account)
{
    public async Task<Outcome<DuesSettings>> ReadAsync(Guid community, DateOnly start, int version, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<DuesSettings>.Fail(Failure.Unauthorized);
        var budget = await budgets.ReadAsync(community, start, version, ct);
        if (budget.Value?.Entry.Approved != true) return Outcome<DuesSettings>.Fail(budget.Error ?? Failure.NotFound);
        return Outcome<DuesSettings>.Success(await settings.ReadAsync(community, start, version, actor, ct));
    }

    public async Task<Outcome<int>> SaveAsync(Guid community, SaveDuesSettings request, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<int>.Fail(Failure.Unauthorized);
        if (request.Preview is null || request.ExpectedRevision is < 0 or int.MaxValue)
            return Outcome<int>.Fail(Failure.Invalid);
        var result = await previews.PreviewAsync(community, request.Preview, ct);
        if (result.Value is null) return new(default, result.Error, result.ValidationErrors);
        if (result.Value.ReserveAccount?.Id != request.Preview.ReserveAccountId)
            return Outcome<int>.Invalid("reserveAccountId", "dues.reserve.account");
        return await settings.AppendAsync(community, request, actor, ct);
    }
}
