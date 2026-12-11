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

public static class MonthlyDues
{
    public static IReadOnlyList<DueShare> Calculate(DateOnly start, int month,
        IReadOnlyList<AllocationShareInput> annualBalances, decimal reserveRate)
    {
        if (month is < 0 or >= 12) throw new DomainRuleException("dues.period.invalid");
        var annual = annualBalances.Sum(row => row.Weight);
        if (!AllocationCalculator.ValidAmount(annual)) throw new DomainRuleException("dues.total.invalid");

        var annualReserve = decimal.Round(annual * reserveRate / 100, 2, MidpointRounding.AwayFromZero);
        var ordinary = MonthlyShares(start, month, annualBalances, annual);
        var reserve = annualReserve == 0 ? new Dictionary<Guid, decimal>() :
            MonthlyShares(start, month, AllocationCalculator.Split(annualReserve, annualBalances)
                .Select(row => new AllocationShareInput(row.PropertyId, row.PropertyName, row.Amount)).ToList(), annualReserve);

        return annualBalances.Select(row => new DueShare(row.PropertyId, row.PropertyName,
            ordinary.GetValueOrDefault(row.PropertyId), reserve.GetValueOrDefault(row.PropertyId))).ToList();
    }

    private static Dictionary<Guid, decimal> MonthlyShares(DateOnly start, int month,
        IReadOnlyList<AllocationShareInput> balances, decimal annualAmount)
    {
        var cents = (long)(annualAmount * 100);
        var schedule = Enumerable.Range(0, 12).Select(index => new ScheduledAmount(start.AddMonths(index),
            EuroMoney.Text((cents / 12 + (index < cents % 12 ? 1 : 0)) / 100m)))
            .Where(item => item.Amount != "0.00").ToList();
        return PropertyInstallments.Generate(balances, schedule)
            .SingleOrDefault(item => item.DueDate == start.AddMonths(month))?.Shares
            .ToDictionary(item => item.PropertyId, item => item.Amount) ?? [];
    }
}
