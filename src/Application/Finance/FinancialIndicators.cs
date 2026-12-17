using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Application.Finance;

public sealed record IndicatorDuplicate(DateOnly Date, string Amount, string Description, int Rows);
public sealed record AccountIndicators(Guid Id, string Name, DateOnly? MovementsUntil, DateTimeOffset? LastImportAt,
    int Movements, int Pending, int Errors, int UndatedErrors, string? OpeningBalance, string? ClosingBalance,
    string NetMovement, string? Difference, int DuplicateGroups, IReadOnlyList<IndicatorDuplicate> Duplicates);
public sealed record FinancialIndicators(DateOnly Start, DateOnly End, DateOnly Today, DateOnly CutOff, bool Closed,
    IReadOnlyList<AccountIndicators> Accounts);

public sealed record IndicatorMovement(Guid Account, DateOnly Date, string? SignedAmount, string Description, string? Reference);
public sealed record IndicatorSources(IReadOnlyList<IndicatorMovement> Movements,
    IReadOnlyDictionary<Guid, DateTimeOffset> LastImports, IReadOnlyDictionary<Guid, decimal> OpeningBalances);

public enum IndicatorRowKind { Movements, Pending, Errors, Duplicates }
public sealed record IndicatorRow(Guid Batch, Guid Id, int RowNumber, DateOnly? Date, string? Amount, string Description,
    string? Reference, IReadOnlyList<string> Errors);

public interface IFinancialIndicatorReader
{
    Task<DateOnly?> CurrentYearAsync(Guid community, Guid actor, CancellationToken ct);
    Task<IndicatorSources> ReadAsync(Guid community, Guid actor, DateOnly start, DateOnly end, CancellationToken ct);
    Task<DateOnly?> YearEndAsync(Guid community, Guid actor, DateOnly start, CancellationToken ct);
    Task<IReadOnlyList<IndicatorRow>?> RowsAsync(Guid community, Guid actor, Guid account, DateOnly start, DateOnly end,
        IndicatorRowKind kind, PageQuery page, CancellationToken ct);
}

public static class FinancialIndicatorCalculator
{
    public const int DuplicateSampleSize = 20;

    public static AccountIndicators Account(YearEndAccount account, IReadOnlyList<IndicatorMovement> movements,
        DateTimeOffset? lastImport, decimal? opening)
    {
        var net = 0m;
        foreach (var movement in movements)
            if (EuroMoney.TryParse(movement.SignedAmount, out var amount, true)) net += amount;
        decimal? closing = EuroMoney.TryParse(account.ConfirmedBalance, out var confirmed, true) ? confirmed : null;
        var duplicates = movements
            .GroupBy(m => (m.Date, m.SignedAmount, m.Description, m.Reference))
            .Where(group => group.Count() > 1)
            .OrderBy(group => group.Key.Date).ThenBy(group => group.Key.Description, StringComparer.Ordinal)
            .Select(group => new IndicatorDuplicate(group.Key.Date, group.Key.SignedAmount ?? "", group.Key.Description, group.Count()))
            .ToList();
        return new(account.Id, account.Name, movements.Count == 0 ? null : movements.Max(m => m.Date), lastImport,
            account.Movements, account.Pending, account.Errors, account.UndatedErrors,
            opening is decimal start ? EuroMoney.Text(start) : null, closing is decimal end ? EuroMoney.Text(end) : null,
            EuroMoney.Text(net), opening is decimal from && closing is decimal to ? EuroMoney.Text(to - from - net) : null,
            duplicates.Count, duplicates.Take(DuplicateSampleSize).ToList());
    }
}

public sealed class FinancialIndicatorService(ICurrentAccount current, IYearEndRepository years, IFinancialIndicatorReader reader)
    : BaseLogic(current)
{
    public async Task<Outcome<FinancialIndicators>> ReadAsync(Guid community, DateOnly? start, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<FinancialIndicators>.Fail(Failure.Unauthorized);
        var year = start ?? await reader.CurrentYearAsync(community, actor, ct);
        if (year is not DateOnly first) return Outcome<FinancialIndicators>.Fail(Failure.NotFound);
        var review = await years.ReviewAsync(community, actor, first, ct);
        if (review is null) return Outcome<FinancialIndicators>.Fail(Failure.NotFound);
        var sources = await reader.ReadAsync(community, actor, review.Start, review.End, ct);
        var movements = sources.Movements.ToLookup(m => m.Account);
        var accounts = review.Accounts.Select(account => FinancialIndicatorCalculator.Account(account,
            movements[account.Id].ToList(),
            sources.LastImports.TryGetValue(account.Id, out var imported) ? imported : null,
            sources.OpeningBalances.TryGetValue(account.Id, out var opening) ? opening : null)).ToList();
        var cutOff = review.Today < review.End ? review.Today : review.End;
        return Outcome<FinancialIndicators>.Success(new(review.Start, review.End, review.Today, cutOff,
            review.Closure is not null, accounts));
    }

    public async Task<Outcome<PageWindow<IndicatorRow>>> RowsAsync(Guid community, Guid account, DateOnly? start,
        IndicatorRowKind kind, PageQuery page, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<PageWindow<IndicatorRow>>.Fail(Failure.Unauthorized);
        if (!Enum.IsDefined(kind)) return Outcome<PageWindow<IndicatorRow>>.Invalid("kind", "indicator.kind.invalid");
        var invalid = Validation.Check<PageWindow<IndicatorRow>, PageQuery>(new PageQueryValidator(), page);
        if (invalid is not null) return invalid;
        var year = start ?? await reader.CurrentYearAsync(community, actor, ct);
        if (year is not DateOnly first || await reader.YearEndAsync(community, actor, first, ct) is not DateOnly end)
            return Outcome<PageWindow<IndicatorRow>>.Fail(Failure.NotFound);
        var rows = await reader.RowsAsync(community, actor, account, first, end, kind, page with { IncludeNext = true }, ct);
        return rows is null
            ? Outcome<PageWindow<IndicatorRow>>.Fail(Failure.NotFound)
            : Outcome<PageWindow<IndicatorRow>>.Success(PageWindow<IndicatorRow>.From(rows, page.Page, page.PageSize));
    }
}
