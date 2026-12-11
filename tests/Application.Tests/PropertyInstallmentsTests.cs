using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Assessments;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class PropertyInstallmentsTests
{
    private static readonly DateOnly Due = new(2028, 2, 29);

    [Fact]
    public void TiedCentsFollowApprovedNamesAndAreNeverCollectedTwice()
    {
        AllocationShareInput[] properties = [new(Guid.NewGuid(), "B", 0.01m), new(Guid.NewGuid(), "A", 0.01m), new(Guid.NewGuid(), "C", 0)];
        var plan = PropertyInstallments.Generate(properties, [new(Due, "0.01"), new(Due, "0.01")]).ToList();
        Assert.Equal([0m, 0.01m, 0m], plan[0].Shares.Select(s => s.Amount));
        Assert.Equal([0.01m, 0m, 0m], plan[1].Shares.Select(s => s.Amount));
        Assert.Equal([1, 2], plan.Select(d => d.Number));
    }

    [Fact]
    public void BothMarginsAreExactAcrossVaryingBalancesAndInstallments()
    {
        var random = new Random(477);
        for (var trial = 0; trial < 200; trial++)
        {
            var properties = Enumerable.Range(1, random.Next(2, 20))
                .Select(i => new AllocationShareInput(Guid.NewGuid(), i.ToString(), random.Next(1, 8000) / 100m)).ToArray();
            var total = properties.Sum(p => p.Weight);
            var remaining = (int)(total * 100);
            var schedule = new List<ScheduledAmount>();
            while (remaining > 0)
            {
                var cents = random.Next(1, remaining + 1);
                schedule.Add(new(Due.AddDays(schedule.Count), EuroMoney.Text(cents / 100m)));
                remaining -= cents;
            }
            var plan = PropertyInstallments.Generate(properties, schedule.AsEnumerable().Reverse().ToArray()).ToArray();
            for (var i = 0; i < plan.Length; i++)
            {
                Assert.Equal(schedule[i].Amount, EuroMoney.Text(plan[i].Shares.Sum(s => s.Amount)));
                Assert.Equal(schedule[i].DueDate, plan[i].DueDate);
                Assert.All(plan[i].Shares, s => Assert.True(s.Amount >= 0));
            }
            foreach (var property in properties)
                Assert.Equal(property.Weight, plan.Sum(d => d.Shares.Single(s => s.PropertyId == property.PropertyId).Amount));
        }
    }

    [Fact]
    public void SupportsMaximumAmountAndRejectsMismatchedTotals()
    {
        AllocationShareInput[] balances = [new(Guid.NewGuid(), "A", AllocationCalculator.MaximumAmount)];
        var result = PropertyInstallments.Generate(balances, [new(Due, "999999999999.98"), new(Due.AddDays(1), "0.01")]).ToArray();
        Assert.Equal(0.01m, Assert.Single(result[1].Shares).Amount);
        Assert.Throws<DomainRuleException>(() => PropertyInstallments.Generate(balances, [new(Due, "1")]).ToArray());
    }
}
