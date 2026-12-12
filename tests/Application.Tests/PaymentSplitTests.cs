using ComunitApp.Domain.Banking;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class PaymentSplitTests
{
    [Theory]
    [InlineData("0")]
    [InlineData("-0.01")]
    [InlineData("0.001")]
    [InlineData("0.100")]
    [InlineData("1,00")]
    [InlineData("1e2")]
    [InlineData("100.01")]
    public void RejectsInvalidOrExcessiveLines(string amount) =>
        Assert.False(PaymentSplit.Fits(200m, [(amount, 100m)]));

    [Fact]
    public void EachCentMustFitBothBalances()
    {
        Assert.False(PaymentSplit.Fits(100m, []));
        Assert.False(PaymentSplit.Fits(100m, [("99.99", 100m), ("0.02", 1m)]));
        Assert.True(PaymentSplit.Fits(100m, [("99.99", 100m), ("0.01", 1m)]));
        Assert.True(PaymentSplit.Fits(100m, [("10", 50m), ("0.01", 1m)]));
        Assert.True(PaymentSplit.Fits(99999999999999999999999999.99m, [("99999999999999999999999999.99", 99999999999999999999999999.99m)]));
    }
}
