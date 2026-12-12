using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Assessments;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Domain.Dues;

public sealed record DueShare(Guid PropertyId, string PropertyName, decimal Ordinary, decimal Reserve)
{
    public decimal Total => Ordinary + Reserve;
    public decimal ReservePercent => Total == 0 ? 0 : decimal.Round(Reserve / Total * 100, 2, MidpointRounding.AwayFromZero);
}

public sealed record DuePeriodAmounts(int Period, Guid PropertyId, decimal Ordinary, decimal Reserve);

public static class MonthlyDues
{
    private const int PeriodCount = 12;

    public static int Period(DateOnly start, DateOnly due) =>
        Enumerable.Range(0, PeriodCount).LastOrDefault(index => start.AddMonths(index) <= due, -1);

    public static IReadOnlyList<DueShare> Calculate(DateOnly start, int month,
        IReadOnlyList<AllocationShareInput> annualBalances, decimal reserveRate,
        IReadOnlyList<DuePeriodAmounts>? consolidated = null, int firstRevisablePeriod = 0)
    {
        if (month is < 0 or >= PeriodCount) throw new DomainRuleException("dues.period.invalid");
        var annual = annualBalances.Sum(row => row.Weight);
        if (!AllocationCalculator.ValidAmount(annual)) throw new DomainRuleException("dues.total.invalid");

        var annualReserve = decimal.Round(annual * reserveRate / 100, 2, MidpointRounding.AwayFromZero);
        var reserveBalances = annualReserve == 0 ? [] : AllocationCalculator.Split(annualReserve, annualBalances)
            .Select(row => new AllocationShareInput(row.PropertyId, row.PropertyName, row.Amount)).ToList();

        var preserved = consolidated?.ToLookup(row => row.Period)
            ?? Array.Empty<DuePeriodAmounts>().ToLookup(row => row.Period);
        var periods = Enumerable.Range(0, PeriodCount).ToArray();
        var ordinary = Schedule(start, periods, annualBalances);
        var reserve = Schedule(start, periods, reserveBalances);

        if (preserved.Any(period => !Matches(ordinary, reserve, start.AddMonths(period.Key), period)))
        {
            var prior = preserved.SelectMany(period => period).ToLookup(row => row.PropertyId);
            var remainingOrdinary = Remaining(annualBalances, prior, row => row.Ordinary);
            var remainingReserve = Remaining(reserveBalances, prior, row => row.Reserve);
            var pending = periods.Where(period => !preserved.Contains(period)).ToArray();
            if (pending.Any(period => period < firstRevisablePeriod))
                throw new DomainRuleException("dues.revision.periods");
            if (preserved.Contains(month))
                throw new DomainRuleException("dues.month.consolidated");
            ordinary = Schedule(start, pending, remainingOrdinary);
            reserve = Schedule(start, pending, remainingReserve);
        }

        var date = start.AddMonths(month);
        return annualBalances.Select(row => new DueShare(row.PropertyId, row.PropertyName,
            Amount(ordinary, date, row.PropertyId), Amount(reserve, date, row.PropertyId))).ToList();
    }

    private static bool Matches(Dictionary<DateOnly, Dictionary<Guid, decimal>> ordinary,
        Dictionary<DateOnly, Dictionary<Guid, decimal>> reserve, DateOnly date, IEnumerable<DuePeriodAmounts> period)
    {
        var actual = period.ToDictionary(row => row.PropertyId);
        return actual.Keys.Concat(ordinary.GetValueOrDefault(date)?.Keys ?? Enumerable.Empty<Guid>())
            .Concat(reserve.GetValueOrDefault(date)?.Keys ?? Enumerable.Empty<Guid>()).Distinct().All(id =>
                Amount(ordinary, date, id) == (actual.GetValueOrDefault(id)?.Ordinary ?? 0) &&
                Amount(reserve, date, id) == (actual.GetValueOrDefault(id)?.Reserve ?? 0));
    }

    private static List<AllocationShareInput> Remaining(IReadOnlyList<AllocationShareInput> balances,
        ILookup<Guid, DuePeriodAmounts> prior, Func<DuePeriodAmounts, decimal> amount)
    {
        var byProperty = balances.ToDictionary(row => row.PropertyId);
        var result = balances.Select(row => row with { Weight = row.Weight - prior[row.PropertyId].Sum(amount) }).ToList();
        if (result.Any(row => row.Weight < 0) ||
            prior.Any(rows => !byProperty.ContainsKey(rows.Key) && rows.Sum(amount) > 0))
            throw new DomainRuleException("dues.revision.overallocated");
        return result;
    }

    private static decimal Amount(Dictionary<DateOnly, Dictionary<Guid, decimal>> schedule, DateOnly date, Guid id) =>
        schedule.GetValueOrDefault(date)?.GetValueOrDefault(id) ?? 0;

    private static Dictionary<DateOnly, Dictionary<Guid, decimal>> Schedule(DateOnly start, IReadOnlyList<int> periods,
        IReadOnlyList<AllocationShareInput> balances)
    {
        var cents = (long)(balances.Sum(row => row.Weight) * 100);
        if (cents == 0 || periods.Count == 0) return [];
        var count = periods.Count;
        var schedule = Enumerable.Range(0, count).Select(index => new ScheduledAmount(start.AddMonths(periods[index]),
            EuroMoney.Text((cents / count + (index < cents % count ? 1 : 0)) / 100m)))
            .Where(item => item.Amount != "0.00").ToList();
        return PropertyInstallments.Generate(balances, schedule).ToDictionary(item => item.DueDate,
            item => item.Shares.ToDictionary(share => share.PropertyId, share => share.Amount));
    }
}
