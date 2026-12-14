using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Application.Identity;
using NSubstitute;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class OutstandingExportTests
{
    [Theory]
    [InlineData(5000, 5000, true)]
    [InlineData(5001, 5000, false)]
    [InlineData(21, 20, false)]
    public async Task OnlyCompleteResultsWithinLimitReachWriter(int count, int size, bool allowed)
    {
        var user = Guid.NewGuid();
        var community = Guid.NewGuid();
        var current = Substitute.For<ICurrentAccount>();
        current.UserId.Returns(user);
        var repository = Substitute.For<IBankReturnRepository>();
        var writer = Substitute.For<IOutstandingCsvWriter>();
        var service = new BankReturnService(current, repository, writer);
        var row = new OutstandingReceipt(Guid.NewGuid(), Guid.NewGuid(), "Ordinary", "1-1", "A",
            new(2026, 12, 1), null, "1.00", "1.00", false, true);
        var report = new OutstandingReport(Enumerable.Repeat(row, size).ToArray(), 1, 5000, size < count, count,
            $"{count}.00", new(2026, 12, 14));
        repository.OutstandingAsync(community, user, new(1, 5000, "A"), default)
            .Returns(Outcome<OutstandingReport>.Success(report));
        writer.Write(report).Returns([1]);
        var result = await service.ExportOutstandingAsync(community, "A", default);
        if (allowed) Assert.NotNull(result.Value);
        else Assert.Equal(Failure.Invalid, result.Error);
        writer.Received(allowed ? 1 : 0).Write(Arg.Any<OutstandingReport>());
    }
}
