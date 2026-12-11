using ComunitApp.Domain.Assessments;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class ReceiptPayersTests
{
    private static OwnershipPeriod Period(DateOnly from, DateOnly? to = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Titular", from, to);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(15, 5)]
    [InlineData(15, 15)]
    [InlineData(15, 31)]
    [InlineData(31, 1)]
    public void WholeTransferMonthOffersBothPeople(int saleDay, int dueDay)
    {
        var sale = new DateOnly(2028, 3, saleDay);
        var seller = Period(new(2020, 1, 1), sale.AddDays(-1));
        var buyer = Period(sale);
        Assert.Equal([seller, buyer], ReceiptPayers.Eligible(new(2028, 3, dueDay), [buyer, seller]));
        Assert.Equal([buyer], ReceiptPayers.Eligible(new(2028, 4, 1), [buyer, seller]));
    }

    [Fact]
    public void OverlapsGapsAndMultipleTransfersCannotSilentlyChooseSomeone()
    {
        var seller = Period(new(2020, 1, 1), new(2028, 3, 10));
        var buyer = Period(new(2028, 3, 11));
        DateOnly due = new(2028, 3, 20);
        Assert.Empty(ReceiptPayers.Eligible(due, [seller, buyer, Period(new(2020, 1, 1))]));
        Assert.Empty(ReceiptPayers.Eligible(due, [seller, buyer with { From = new(2028, 3, 12) }]));
        Assert.Empty(ReceiptPayers.Eligible(due, [seller, buyer with { To = due }, Period(due.AddDays(1))]));
        Assert.Empty(ReceiptPayers.Eligible(due, []));
    }
}
