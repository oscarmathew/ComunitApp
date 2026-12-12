using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Dues;
using ComunitApp.Domain.Communities;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class MonthlyDuesTests
{
    [Theory]
    [InlineData(0.01, 100, 0.01)]
    [InlineData(0.05, 10, 0.01)]
    [InlineData(0.04, 10, 0)]
    [InlineData(100.01, 10, 10)]
    public void MonthlyCentsReconcileAcrossTheExercise(decimal annual, decimal rate, decimal reserve)
    {
        DateOnly start = new(2027, 3, 31);
        var balances = new AllocationShareInput[] { new(Guid.NewGuid(), "A", 0.01m), new(Guid.NewGuid(), "B", annual - 0.01m) };
        var installments = Enumerable.Range(0, 12).SelectMany(month => MonthlyDues.Calculate(start, month, balances, rate)).ToList();
        Assert.Equal(annual, installments.Sum(row => row.Ordinary));
        Assert.Equal(reserve, installments.Sum(row => row.Reserve));
        foreach (var balance in balances)
            Assert.Equal(balance.Weight, installments.Where(row => row.PropertyId == balance.PropertyId).Sum(row => row.Ordinary));
        Assert.All(installments, row => Assert.InRange(row.ReservePercent, 0, 100));
    }

    [Fact]
    public void JulyRevisionPreservesTheFirstSixMonthsAndDistributesTheNewBalance()
    {
        DateOnly start = new(2027, 1, 1);
        var property = Guid.NewGuid();
        var consolidated = Enumerable.Range(0, 6).Select(period => new DuePeriodAmounts(period, property, 100m, 10m)).ToList();
        var revised = new AllocationShareInput[] { new(property, "A", 1320.01m) };

        for (var month = 6; month < 12; month++)
        {
            var next = Assert.Single(MonthlyDues.Calculate(start, month, revised, 10m, consolidated, 6));
            Assert.Equal(month == 6 ? 120.01m : 120m, next.Ordinary);
            Assert.Equal(12m, next.Reserve);
            consolidated.Add(new(month, property, next.Ordinary, next.Reserve));
        }

        Assert.Equal(1320.01m, consolidated.Sum(row => row.Ordinary));
        Assert.Equal(132m, consolidated.Sum(row => row.Reserve));
    }

    [Fact]
    public void ReforecastUsesOnlyPendingPeriodsAndPreservesAlreadyConsolidatedFutureMonths()
    {
        DateOnly start = new(2027, 1, 1);
        var property = Guid.NewGuid();
        var consolidated = Enumerable.Range(0, 6).Append(7).Select(period => new DuePeriodAmounts(period, property, 100m, 0m)).ToArray();
        var revised = new AllocationShareInput[] { new(property, "A", 1300m) };
        Assert.Equal(120m, Assert.Single(MonthlyDues.Calculate(start, 6, revised, 0m, consolidated, 6)).Ordinary);
    }

    [Theory]
    [InlineData(540, 10, "dues.revision.overallocated")]
    [InlineData(1320, 0, "dues.revision.overallocated")]
    [InlineData(1320, 10, "dues.revision.periods")]
    public void ReforecastRejectsNegativeBalancesAndNeverMovesMissingPreRevisionPeriods(decimal annual, decimal rate, string code)
    {
        DateOnly start = new(2027, 1, 1);
        var property = Guid.NewGuid();
        var prior = Enumerable.Range(0, 6).Where(period => annual != 1320 || rate != 10 || period != 4)
            .Select(period => new DuePeriodAmounts(period, property, 100m, 10m)).ToArray();
        var error = Assert.Throws<DomainRuleException>(() => MonthlyDues.Calculate(start, 6,
            [new(property, "A", annual)], rate, prior, 6));
        Assert.Equal(code, error.Message);
    }
}
