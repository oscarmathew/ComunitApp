using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Application.Identity;
using NSubstitute;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class FinancialIndicatorTests
{
    private static readonly Guid AccountId = Guid.NewGuid();
    private static readonly DateOnly Day = new(2026, 3, 10);

    private static YearEndAccount Account(string? closing) => new(AccountId, "Compte", 3, 1, 1, 0, closing, closing is null ? null : 1);
    private static IndicatorMovement Movement(string amount, string description = "Rebut", string? reference = null, int day = 0) =>
        new(AccountId, Day.AddDays(day), amount, description, reference);

    [Fact]
    public void DifferenceComparesConfirmedBalancesWithImportedMovements()
    {
        var result = FinancialIndicatorCalculator.Account(Account("150.00"),
            [Movement("100.00"), Movement("-30.50", "Llum", day: 5)], null, 80m);
        Assert.Equal("69.50", result.NetMovement);
        Assert.Equal("80.00", result.OpeningBalance);
        Assert.Equal("150.00", result.ClosingBalance);
        Assert.Equal("0.50", result.Difference);
        Assert.Equal(Day.AddDays(5), result.MovementsUntil);
        Assert.Equal((3, 1, 1, 0), (result.Movements, result.Pending, result.Errors, result.UndatedErrors));
    }

    [Fact]
    public void ReconciledYearHasZeroDifferenceAndZeroBalancesAreValid()
    {
        var result = FinancialIndicatorCalculator.Account(Account("0.00"), [Movement("-12.00")], null, 12m);
        Assert.Equal("0.00", result.Difference);
    }

    [Theory]
    [InlineData(null, 10)]
    [InlineData("10.00", null)]
    public void DifferenceIsUnknownWithoutBothConfirmedBalances(string? closing, int? opening)
    {
        var result = FinancialIndicatorCalculator.Account(Account(closing), [Movement("5.00")], null, opening);
        Assert.Null(result.Difference);
        Assert.Equal("5.00", result.NetMovement);
    }

    [Fact]
    public void AccountWithoutMovementsReportsNoDateAndZeroNet()
    {
        var result = FinancialIndicatorCalculator.Account(Account(null), [], null, null);
        Assert.Null(result.MovementsUntil);
        Assert.Equal("0.00", result.NetMovement);
        Assert.Equal(0, result.DuplicateGroups);
    }

    [Fact]
    public void DuplicatesRequireEqualDateAmountDescriptionAndReference()
    {
        var result = FinancialIndicatorCalculator.Account(Account(null), [
            Movement("10.00", reference: "A"), Movement("10.00", reference: "A"), Movement("10.00", reference: "A"),
            Movement("10.00", reference: "B"), Movement("10.00", "Altres", "A"), Movement("11.00", reference: "A"),
            Movement("10.00", reference: "A", day: 1)], null, null);
        var duplicate = Assert.Single(result.Duplicates);
        Assert.Equal(1, result.DuplicateGroups);
        Assert.Equal(new IndicatorDuplicate(Day, "10.00", "Rebut", 3), duplicate);
    }

    [Fact]
    public void DuplicateSampleIsBoundedButCountIsComplete()
    {
        var movements = Enumerable.Range(0, 25).SelectMany(day => new[] { Movement("1.00", day: day), Movement("1.00", day: day) }).ToList();
        var result = FinancialIndicatorCalculator.Account(Account(null), movements, null, null);
        Assert.Equal(25, result.DuplicateGroups);
        Assert.Equal(FinancialIndicatorCalculator.DuplicateSampleSize, result.Duplicates.Count);
    }

    [Fact]
    public async Task ServiceRequiresUserAndYearAndComposesAccounts()
    {
        var current = Substitute.For<ICurrentAccount>(); var years = Substitute.For<IYearEndRepository>();
        var reader = Substitute.For<IFinancialIndicatorReader>(); var community = Guid.NewGuid();
        var service = new FinancialIndicatorService(current, years, reader);
        Assert.Equal(Failure.Unauthorized, (await service.ReadAsync(community, null, default)).Error);

        var user = Guid.NewGuid(); current.UserId.Returns(user);
        Assert.Equal(Failure.NotFound, (await service.ReadAsync(community, null, default)).Error);
        var start = new DateOnly(2026, 1, 1); var end = new DateOnly(2026, 12, 31);
        reader.CurrentYearAsync(community, user, default).Returns(start);
        Assert.Equal(Failure.NotFound, (await service.ReadAsync(community, null, default)).Error);

        var imported = DateTimeOffset.UtcNow;
        years.ReviewAsync(community, user, start, default).Returns(new YearEndReview(start, end, new(2026, 6, 1), 1, 1,
            [Account("20.00")], new("0.00", "0.00", "0.00", "0.00"), new string('0', 64), null));
        reader.ReadAsync(community, user, start, end, default).Returns(new IndicatorSources([Movement("15.00")],
            new Dictionary<Guid, DateTimeOffset> { [AccountId] = imported }, new Dictionary<Guid, decimal> { [AccountId] = 5m }));
        var result = (await service.ReadAsync(community, null, default)).Value!;
        Assert.Equal(new DateOnly(2026, 6, 1), result.CutOff);
        Assert.False(result.Closed);
        var account = Assert.Single(result.Accounts);
        Assert.Equal(("0.00", imported), (account.Difference, account.LastImportAt));
    }

    [Fact]
    public async Task RowsRequireUserValidKindPageAndKnownYear()
    {
        var current = Substitute.For<ICurrentAccount>(); var years = Substitute.For<IYearEndRepository>();
        var reader = Substitute.For<IFinancialIndicatorReader>(); var community = Guid.NewGuid();
        var service = new FinancialIndicatorService(current, years, reader);
        Assert.Equal(Failure.Unauthorized, (await service.RowsAsync(community, AccountId, null, IndicatorRowKind.Pending, new(), default)).Error);

        var user = Guid.NewGuid(); current.UserId.Returns(user);
        Assert.Equal(Failure.Invalid, (await service.RowsAsync(community, AccountId, null, (IndicatorRowKind)9, new(), default)).Error);
        Assert.Equal(Failure.Invalid, (await service.RowsAsync(community, AccountId, null, IndicatorRowKind.Pending, new(PageSize: 101), default)).Error);
        Assert.Equal(Failure.NotFound, (await service.RowsAsync(community, AccountId, null, IndicatorRowKind.Pending, new(), default)).Error);

        var start = new DateOnly(2026, 1, 1); var end = new DateOnly(2026, 12, 31);
        reader.CurrentYearAsync(community, user, default).Returns(start);
        Assert.Equal(Failure.NotFound, (await service.RowsAsync(community, AccountId, null, IndicatorRowKind.Pending, new(), default)).Error);

        reader.YearEndAsync(community, user, start, default).Returns(end);
        reader.RowsAsync(community, user, AccountId, start, end, IndicatorRowKind.Pending, Arg.Any<PageQuery>(), default)
            .Returns((IReadOnlyList<IndicatorRow>?)null);
        Assert.Equal(Failure.NotFound, (await service.RowsAsync(community, AccountId, null, IndicatorRowKind.Pending, new(), default)).Error);

        var rows = new[] { Row(1), Row(2), Row(3) };
        reader.RowsAsync(community, user, AccountId, start, end, IndicatorRowKind.Pending,
            new PageQuery(1, 2, IncludeNext: true), default).Returns(rows);
        var page = (await service.RowsAsync(community, AccountId, null, IndicatorRowKind.Pending, new(1, 2), default)).Value!;
        Assert.Equal([1, 2], page.Items.Select(r => r.RowNumber));
        Assert.True(page.HasNext);
    }

    private static IndicatorRow Row(int number) => new(Guid.NewGuid(), Guid.NewGuid(), number, Day, "1.00", "Rebut", null, []);
}
