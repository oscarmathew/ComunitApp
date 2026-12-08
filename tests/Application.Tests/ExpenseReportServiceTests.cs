using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Finance;
using ComunitApp.Application.Identity;
using NSubstitute;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class ExpenseReportServiceTests
{
    [Fact]
    public async Task ReportsRequireLocalAdministrationValidatePeriodsAndNeverReturnPartialExports()
    {
        var reader = Substitute.For<IExpenseReportReader>(); var writer = Substitute.For<IExpenseCsvWriter>();
        var access = Substitute.For<ICommunityAccessPolicy>(); var current = Substitute.For<ICurrentAccount>();
        var community = Guid.NewGuid(); var user = Guid.NewGuid(); current.UserId.Returns(user);
        var service = new ExpenseReportService(reader, writer, access, current);
        Assert.Equal(Failure.NotFound, (await service.ReadAsync(community, new(), default)).Error);
        Assert.Equal(Failure.NotFound, (await service.ExportAsync(community, new(), default)).Error);
        access.CanAdministerAsync(community, default).Returns(true);
        Assert.Equal(Failure.Invalid, (await service.ReadAsync(community, new(new(2026, 12, 9), new(2026, 12, 8)), default)).Error);
        Assert.Equal(Failure.Invalid, (await service.ReadAsync(community, new(PageSize: 101), default)).Error);
        Assert.Equal(Failure.Invalid, (await service.ReadAsync(community, new(SortBy: "unapproved"), default)).Error);
        await reader.DidNotReceive().ReadAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<ExpenseReportQuery>(), default);
        var row = new ExpenseDetails(Guid.NewGuid(), Guid.NewGuid(), "Aigua", new(2026, 12, 8), "Test", "12.30", "EUR", "Manual", DateTimeOffset.UtcNow);
        reader.ReadExportAsync(community, user, Arg.Any<ExpenseReportQuery>(), 5000, default).Returns(Enumerable.Repeat(row, 5001).ToArray());
        Assert.Equal(Failure.Invalid, (await service.ExportAsync(community, new(), default)).Error);
        writer.DidNotReceive().Write(Arg.Any<IReadOnlyList<ExpenseDetails>>());
        reader.ReadExportAsync(community, user, Arg.Any<ExpenseReportQuery>(), 5000, default).Returns([row]);
        writer.Write(Arg.Any<IReadOnlyList<ExpenseDetails>>()).Returns([1, 2, 3]);
        var exported = (await service.ExportAsync(community, new(), default)).Value!;
        Assert.Equal("comunitapp-despeses.csv", exported.FileName); Assert.Equal("text/csv; charset=utf-8", exported.ContentType);
        Assert.Equal(new byte[] { 1, 2, 3 }, exported.Content);
    }
}
