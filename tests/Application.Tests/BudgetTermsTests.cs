using ComunitApp.Domain.Budgets;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class BudgetTermsTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData("0", true)]
    [InlineData("100.000000", true)]
    [InlineData("99.999999", true)]
    [InlineData("100.000001", false)]
    [InlineData("0.0000001", false)]
    [InlineData("1e2", false)]
    [InlineData("-0", false)]
    [InlineData("", false)]
    public void OptionalReserveIsAnExactPercentage(string? input, bool valid) =>
        Assert.Equal(valid, BudgetTerms.ValidReserve(input));

    [Theory]
    [InlineData("0.00", true)]
    [InlineData("99999999999999999999999999.99", true)]
    [InlineData("-0.00", false)]
    [InlineData("0.001", false)]
    [InlineData("1e3", false)]
    public void BudgetLinesUseUnsignedEuroAmounts(string input, bool valid) =>
        Assert.Equal(valid, BudgetTerms.ValidAmount(input));

    [Fact]
    public void FiscalYearCanCrossCalendarYearsAndIncludeLeapDay()
    {
        Assert.True(BudgetTerms.ValidPeriod(new(2023, 7, 1), new(2024, 6, 30)));
        Assert.False(BudgetTerms.ValidPeriod(new(2023, 7, 1), new(2024, 7, 1)));
    }
}
