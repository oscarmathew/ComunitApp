using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Dues;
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
}
