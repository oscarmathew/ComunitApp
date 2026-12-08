using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Finance;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;
using NSubstitute;
using Xunit;
namespace ComunitApp.Application.Tests;

public sealed class FinancialServiceTests
{
    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.001")]
    [InlineData("1.000")]
    [InlineData("1e2")]
    [InlineData("1,20")]
    [InlineData("+1")]
    public void EuroAmountsRejectUnsupportedInputsWithoutRounding(string value) => Assert.False(EuroMoney.TryParse(value, out _));
    [Fact]
    public void ExactMoneyAndImmutableAuditAreValidated()
    {
        Assert.True(EuroMoney.TryParse("99999999999999999999999999.99", out var amount)); Assert.Equal("99999999999999999999999999.99", EuroMoney.Text(amount));
        Assert.Throws<DomainRuleException>(() => new Expense(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new(2026, 12, 8), "Test", "1.001", Guid.NewGuid(), DateTimeOffset.UtcNow, "Manual"));
        var row = new StatementImportRow(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 2, new(2026, 12, 8), null, "Test", "-1", null, []);
        row.Review("Created", row.Id, Guid.NewGuid(), DateTimeOffset.UtcNow, null); Assert.Equal(2, row.Version);
        Assert.Throws<DomainRuleException>(() => row.Review("Ignored", null, Guid.NewGuid(), DateTimeOffset.UtcNow, null));
    }
    [Fact]
    public async Task ExpensesUseAuthenticatedAuditAndRejectForeignCurrencyBeforePersistence()
    {
        var repo = Substitute.For<IExpenseRepository>(); var access = Substitute.For<ICommunityAccessPolicy>(); var current = Substitute.For<ICurrentAccount>(); var community = Guid.NewGuid(); var user = Guid.NewGuid(); current.UserId.Returns(user); access.CanAdministerAsync(community, default).Returns(true);
        var service = new ExpenseService(repo, access, current, new FixedTime()); var input = new ExpenseInput(Guid.NewGuid(), Guid.NewGuid(), new(2026, 12, 8), " Test ", "12.30");
        Assert.Equal(Failure.Invalid, (await service.CreateAsync(community, input with { Currency = "USD" }, default)).Error);
        Assert.Equal(Failure.Invalid, (await service.CreateAsync(community, input with { Amount = "12.301" }, default)).Error);
        await repo.DidNotReceive().CreateAsync(Arg.Any<Expense>(), default);
        repo.CreateAsync(Arg.Any<Expense>(), default).Returns(new FinancialWrite<ExpenseDetails>(FinancialWriteStatus.Written, new(input.RequestId, input.CategoryId, "Test", input.Date, "Test", "12.30", "EUR", "Manual", FixedTime.Now)));
        Assert.Null((await service.CreateAsync(community, input, default)).Error);
        await repo.Received().CreateAsync(Arg.Is<Expense>(e => e.CreatedByUserId == user && e.CreatedAt == FixedTime.Now && e.Origin == "Manual" && e.Amount == 12.30m), default);
        access.CanAdministerAsync(community, default).Returns(false);
        Assert.Equal(Failure.NotFound, (await service.CreateAsync(community, input, default)).Error);
    }
    [Fact]
    public void InvalidOrIncomingRowsCannotBeLinkedOrCreatedAsExpenses()
    {
        var community = Guid.NewGuid();var batch = Guid.NewGuid();var actor = Guid.NewGuid();
        foreach(var amount in new[]{"0","1.20","-1.201"}){
            var row = new StatementImportRow(community,batch,Guid.NewGuid(),2,new(2026,12,8),null,"Test",amount,null,[]);
            Assert.False(row.CanIncorporateExpense);
            Assert.Throws<DomainRuleException>(()=>row.Review("Linked",Guid.NewGuid(),actor,FixedTime.Now,null));
        }
        var valid = new StatementImportRow(community,batch,Guid.NewGuid(),2,new(2026,12,8),null,"Test","-1.20",null,[]);
        Assert.Throws<DomainRuleException>(()=>valid.Review("Created",Guid.NewGuid(),actor,FixedTime.Now,null));
    }
    private sealed class FixedTime : TimeProvider { public static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
}
