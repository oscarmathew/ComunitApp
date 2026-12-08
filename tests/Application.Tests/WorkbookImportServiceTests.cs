using ComunitApp.Application.Banking;
using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Finance;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Banking;
using NSubstitute;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class WorkbookImportServiceTests
{
    [Fact]
    public async Task WorkbookReadsRequireAccountAccessAndInspectionCannotPersistAnything()
    {
        var repository = Substitute.For<IStatementRepository>(); var accounts = Substitute.For<IBankAccountRepository>();
        var excel = Substitute.For<IWorkbookStatementParser>(); var current = Substitute.For<ICurrentAccount>();
        var user = Guid.NewGuid(); var community = Guid.NewGuid(); var account = Guid.NewGuid(); current.UserId.Returns(user);
        var service = new StatementImportService(repository, accounts, Substitute.For<IBankStatementParser>(), Substitute.For<ICommunityAccessPolicy>(), current, TimeProvider.System, excel);
        using var file = new MemoryStream();
        Assert.Equal(Failure.NotFound, (await service.InspectWorkbookAsync(community, account, file, default)).Error);
        await excel.DidNotReceive().InspectAsync(Arg.Any<Stream>(), default);
        accounts.GetAsync(community, account, user, default).Returns(new AccountDetails(account, "Test", "EUR"));
        excel.InspectAsync(file, default).Returns(new StatementWorkbook([new("1", "Fictici")]));
        Assert.Single((await service.InspectWorkbookAsync(community, account, file, default)).Value!.Sheets);
        await repository.DidNotReceive().StoreAsync(Arg.Any<StatementBatch>(), Arg.Any<IReadOnlyList<StatementImportRow>>(), default);
        excel.ParseAsync(file, "1", Arg.Any<StatementMapping>(), 2, default).Returns(new StatementPreview([], [
            new(2, new DateOnly(2026, 12, 8), null, "Fictici", "-12.301", null, [], "USD")], new string('A', 64)));
        repository.StoreAsync(Arg.Any<StatementBatch>(), Arg.Any<IReadOnlyList<StatementImportRow>>(), default)
            .Returns(new FinancialWrite<UploadResult>(FinancialWriteStatus.Written, new(Guid.NewGuid(), false)));
        Assert.Null((await service.UploadWorkbookAsync(community, account, file, "1", new(';', "dd/MM/yyyy", ',', 0, 1, 2, CurrencyColumn: 3), default)).Error);
        await repository.Received().StoreAsync(Arg.Is<StatementBatch>(batch => batch.CreatedByUserId == user && batch.AccountId == account),
            Arg.Is<IReadOnlyList<StatementImportRow>>(rows => rows.Count == 1 && rows[0].ErrorCodes.Contains("statement.amount.invalid") && rows[0].ErrorCodes.Contains("statement.currency.invalid")), default);
    }
}
