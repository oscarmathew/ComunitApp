using ComunitApp.Domain.Banking;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class StatementCreditTests
{
    private static StatementImportRow Row(string? amount, DateOnly? date, params string[] errors) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, date, null, "Payment", amount, null, errors);

    [Theory]
    [InlineData(null)]
    [InlineData("-1.00")]
    [InlineData("0.00")]
    [InlineData("1.001")]
    [InlineData("1e2")]
    public void InvalidOrNonPositiveAmountsAreExcluded(string? amount) =>
        Assert.Null(Row(amount, new(2026, 12, 1)).PendingCredit());

    [Fact]
    public void OnlyValidPendingCreditsAreEligible()
    {
        var date = new DateOnly(2026, 12, 1);
        Assert.Null(Row("1.20", null).PendingCredit());
        Assert.Null(Row("1.20", date, "statement.currency.invalid").PendingCredit());
        var row = Row("1.20", date);
        Assert.Equal(1.20m, row.PendingCredit());
        Assert.False(row.CanIncorporateExpense);
        row.Review("Ignored", null, Guid.NewGuid(), DateTimeOffset.UtcNow, null);
        Assert.Null(row.PendingCredit());
    }
}
