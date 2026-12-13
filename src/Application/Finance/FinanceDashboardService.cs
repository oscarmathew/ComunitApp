using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;

namespace ComunitApp.Application.Finance;

public sealed record AccountClosing(string Name, DateOnly? Date, string? Amount);
public sealed record MonthlyFlow(DateOnly Month, string Incoming, string Outgoing, int Pending);
public sealed record ExpenseGroup(string Name, string Amount);
public sealed record DashboardBudget(DateOnly Start, DateOnly End, int Version, string Planned, string? Reserve);
public sealed record DashboardDebt(int Count, string Amount);
public sealed record FinanceDashboard(DateOnly Today, IReadOnlyList<AccountClosing> Accounts, DashboardDebt Receipts,
    DashboardDebt Expenses, IReadOnlyList<MonthlyFlow> Flows, DashboardBudget? Budget,
    DateOnly SpendingFrom, IReadOnlyList<ExpenseGroup> Spending);

public interface IFinanceDashboardRepository
{
    Task<FinanceDashboard?> ReadAsync(Guid community, Guid actor, CancellationToken ct);
}

public sealed class FinanceDashboardService(ICurrentAccount current, IFinanceDashboardRepository repository) : BaseLogic(current)
{
    public async Task<Outcome<FinanceDashboard>> ReadAsync(Guid community, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<FinanceDashboard>.Fail(Failure.Unauthorized);
        var dashboard = await repository.ReadAsync(community, actor, ct);
        return dashboard is null ? Outcome<FinanceDashboard>.Fail(Failure.NotFound) : Outcome<FinanceDashboard>.Success(dashboard);
    }
}
