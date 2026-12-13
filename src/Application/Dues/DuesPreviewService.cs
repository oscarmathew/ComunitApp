using System.Globalization;
using ComunitApp.Application.Allocation;
using ComunitApp.Application.Budgets;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Dues;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Application.Dues;

public sealed record CategoryRule(Guid CategoryId, Guid RuleId);
public sealed record DuesPreviewInput(DateOnly BudgetStart, int BudgetVersion, DateOnly DueDate,
    Guid CollectionAccountId, Guid? ReserveAccountId, IReadOnlyList<CategoryRule> Rules);
public sealed record DueAmounts(string Ordinary, string Reserve, string Total, string ReservePercent);
public sealed record PropertyDue(Guid PropertyId, string PropertyName, DueAmounts Amounts);
public sealed record DuesPreview(DateOnly DueDate, string? ReserveRate, AccountDetails CollectionAccount, AccountDetails? ReserveAccount,
    DueAmounts Totals, IReadOnlyList<PropertyDue> Properties, IReadOnlyList<AllocationPreviewExclusion> Excluded);

public sealed class DuesPreviewService(ICurrentAccount account, BudgetService budgets, AllocationRuleService allocation,
    IBankAccountRepository accounts, TimeProvider clock) : BaseLogic(account)
{
    public Task<Outcome<DuesPreview>> PreviewAsync(Guid community, DuesPreviewInput input, CancellationToken ct) =>
        PreviewAsync(community, input, [], ct);

    internal async Task<Outcome<DuesPreview>> PreviewAsync(Guid community, DuesPreviewInput input,
        IReadOnlyList<DuePeriodAmounts> consolidated, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<DuesPreview>.Fail(Failure.Unauthorized);
        var result = await budgets.ReadAsync(community, input.BudgetStart, input.BudgetVersion, ct);
        if (result.Value is not { } budget) return Outcome<DuesPreview>.Fail(result.Error ?? Failure.NotFound);
        var entry = budget.Entry;
        if (!entry.Approved || entry.EffectiveFrom is not { } effective || input.DueDate < effective || input.DueDate > entry.End)
            return Outcome<DuesPreview>.Invalid("dueDate", "dues.budget.inactive");
        var versions = await budgets.ListAsync(community, ct);
        if (versions.Value is null) return Outcome<DuesPreview>.Fail(versions.Error ?? Failure.NotFound);
        if (versions.Value.Any(row => row.Start == entry.Start && row.Approved && row.EffectiveFrom <= input.DueDate && row.Version > entry.Version))
            return Outcome<DuesPreview>.Invalid("dueDate", "dues.budget.inactive");

        var collection = await accounts.GetAsync(community, input.CollectionAccountId, actor, ct);
        if (collection?.Currency != EuroMoney.Currency)
            return Outcome<DuesPreview>.Invalid("collectionAccountId", "dues.account.invalid");
        AccountDetails? reserve = null;
        if (entry.ReserveRate is not null)
        {
            if (input.ReserveAccountId is not Guid reserveId || reserveId == collection.Id)
                return Outcome<DuesPreview>.Invalid("reserveAccountId", "dues.reserve.account");
            reserve = await accounts.GetAsync(community, reserveId, actor, ct);
            if (reserve?.Currency != EuroMoney.Currency)
                return Outcome<DuesPreview>.Invalid("reserveAccountId", "dues.reserve.account");
        }

        var lines = budget.Lines.Where(line => line.Amount != "0.00")
            .Select(line => new BudgetLineInput(line.Id, line.Amount)).ToList();
        var resultDue = await ProjectAsync(community, entry.Start, MonthlyDues.Period(entry.Start, input.DueDate),
            effective, entry.ReserveRate, lines, input.Rules, consolidated, ct);
        if (resultDue.Value is not { } projection) return new(default, resultDue.Error, resultDue.ValidationErrors);
        return Outcome<DuesPreview>.Success(new(input.DueDate, entry.ReserveRate, collection, reserve,
            projection.Totals, projection.Properties, projection.Excluded));
    }

    internal async Task<Outcome<DueProjection>> ProjectAsync(Guid community, DateOnly start, int month,
        DateOnly effective, string? reserveRate, IReadOnlyList<BudgetLineInput> lines, IReadOnlyList<CategoryRule> rules,
        IReadOnlyList<DuePeriodAmounts> consolidated, CancellationToken ct)
    {
        if (lines.Count == 0) return Outcome<DueProjection>.Invalid("budget", "dues.total.invalid");
        if (rules is null || rules.Count != lines.Count ||
            rules.Any(row => row is null || row.RuleId == Guid.Empty) ||
            !rules.Select(row => row.CategoryId).ToHashSet().SetEquals(lines.Select(row => row.Id)))
            return Outcome<DueProjection>.Invalid("rules", "dues.rules.required");
        var byCategory = rules.ToDictionary(row => row.CategoryId, row => row.RuleId);
        var balances = new Dictionary<Guid, AllocationShareInput>();
        var excluded = new Dictionary<Guid, AllocationPreviewExclusion>();
        var instant = clock.GetUtcNow();
        foreach (var line in lines)
        {
            var ruleId = byCategory[line.Id];
            var rule = await allocation.GetAsync(community, ruleId, ct);
            if (rule.Value is not { } details || (details.ExpenseCategoryId is Guid category && category != line.Id))
                return Outcome<DueProjection>.Invalid("rules", "dues.rule.invalid");
            var split = await allocation.PreviewAsync(community, ruleId, new(line.Amount, instant), ct);
            if (split.Value is not { } preview) return new(default, split.Error, split.ValidationErrors);
            if (preview.RuleVersion != details.Version) return Outcome<DueProjection>.Fail(Failure.Conflict);
            foreach (var share in preview.Shares)
            {
                var amount = decimal.Parse(share.Amount, CultureInfo.InvariantCulture);
                var existing = balances.GetValueOrDefault(share.PropertyId);
                balances[share.PropertyId] = new(share.PropertyId, share.PropertyName, (existing?.Weight ?? 0) + amount);
            }
            foreach (var item in preview.Excluded) excluded[item.PropertyId] = item;
        }

        var rate = reserveRate is null ? 0 : decimal.Parse(reserveRate, CultureInfo.InvariantCulture);
        var ordered = balances.Values.OrderBy(row => row.PropertyName, StringComparer.Ordinal).ThenBy(row => row.PropertyId).ToList();
        IReadOnlyList<DueShare> rows;
        try { rows = MonthlyDues.Calculate(start, month, ordered, rate, consolidated, MonthlyDues.Period(start, effective)); }
        catch (DomainRuleException error) { return Outcome<DueProjection>.Invalid("budget", error.Message); }
        var totals = new DueShare(Guid.Empty, "", rows.Sum(row => row.Ordinary), rows.Sum(row => row.Reserve));
        return Outcome<DueProjection>.Success(new(Amounts(totals),
            rows.Select(row => new PropertyDue(row.PropertyId, row.PropertyName, Amounts(row))).ToList(),
            excluded.Values.OrderBy(row => row.PropertyName, StringComparer.Ordinal).ThenBy(row => row.PropertyId).ToList()));
    }

    internal static DueAmounts Amounts(DueShare row) =>
        new(EuroMoney.Text(row.Ordinary), EuroMoney.Text(row.Reserve), EuroMoney.Text(row.Total),
            row.ReservePercent.ToString("0.00", CultureInfo.InvariantCulture));
}
