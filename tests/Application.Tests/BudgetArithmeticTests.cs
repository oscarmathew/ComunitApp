using ComunitApp.Domain.Budgets;
using ComunitApp.Domain.Communities;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class BudgetArithmeticTests
{
    [Fact]
    public void EmptySeriesTotalsZero() =>
        Assert.Equal("0.00", BudgetArithmetic.SumEuroAmounts([]));

    [Theory]
    [InlineData("0.10", "0.20", "0.30")]
    [InlineData("0.99", "0.01", "1.00")]
    [InlineData("-0.02", "0.01", "-0.01")]
    [InlineData("-0.01", "0.01", "0.00")]
    [InlineData("00001", "2.3", "3.30")]
    public void ReturnsAnExactCanonicalTotal(string first, string second, string total) =>
        Assert.Equal(total, BudgetArithmetic.SumEuroAmounts([first, second]));

    [Fact]
    public void ManyLargeAmountsPreserveTheFinalCentRegardlessOfOrder()
    {
        var lines = Enumerable.Repeat("99999999999999999999999999.99", 1000).Append("0.01").ToArray();
        const string expected = "99999999999999999999999999990.01";
        Assert.Equal(expected, BudgetArithmetic.SumEuroAmounts(lines));
        Assert.Equal(expected, BudgetArithmetic.SumEuroAmounts(lines.Reverse()));
    }

    [Theory]
    [InlineData("1.001")]
    [InlineData("1.000")]
    [InlineData("1,50")]
    [InlineData("1e2")]
    [InlineData("NaN")]
    [InlineData(" 1")]
    [InlineData("")]
    [InlineData("100000000000000000000000000")]
    public void InvalidLineRejectsTheWholeCalculation(string invalid)
    {
        var error = Assert.Throws<DomainRuleException>(() => BudgetArithmetic.SumEuroAmounts(["12.00", invalid, "1"]));
        Assert.Equal("budget.amount.invalid", error.Message);
    }
}
