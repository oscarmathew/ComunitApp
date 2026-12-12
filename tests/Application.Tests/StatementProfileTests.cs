using System.Text.Json;
using ComunitApp.Application.Banking;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Communities;
using NSubstitute;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class StatementProfileTests
{
    private static readonly StatementMapping Valid = new(';', "dd/MM/yyyy", ',', 0, 1, 2);
    [Theory]
    [InlineData(-1, 1, 2)]
    [InlineData(0, 0, 2)]
    [InlineData(0, 1, 100)]
    public void InvalidColumnsAreRejectedBeforeAnyFileIsRead(int date, int description, int amount)
    {
        var mapping = Valid with { DateColumn = date, DescriptionColumn = description, AmountColumn = amount };
        Assert.False(mapping.IsValid());
        Assert.Throws<DomainRuleException>(() => mapping.ToLayout());
    }
    [Fact]
    public void LayoutChecksAllOptionalColumnsAndBothAmountModes()
    {
        Assert.False((Valid with { ReferenceColumn = 0 }).IsValid());
        Assert.False((Valid with { EmitterColumn = 0 }).IsValid());
        Assert.DoesNotContain("EmitterColumn", JsonSerializer.Serialize(Valid));
        Assert.False((Valid with { DebitColumn = 3 }).IsValid());
        Assert.False((Valid with { AmountColumn = null, DebitColumn = 2 }).IsValid());
        Assert.False((Valid with { DateFormat = "d/M/yyyy" }).IsValid());
        Assert.False((Valid with { DecimalSeparator = '|' }).IsValid());
        Assert.False((Valid with { Delimiter = '|' }).IsValid());
        var separate = Valid with { AmountColumn = null, DebitColumn = 2, CreditColumn = 3, CurrencyColumn = 4, ValueDateColumn = 5, ReferenceColumn = 6, EmitterColumn = 7, HasHeader = false, OutflowsAreNegative = false };
        Assert.True(separate.IsValid());
        Assert.Equal(separate, StatementMapping.FromLayout(separate.ToLayout()));
        Assert.Equal(separate.ToLayout(), separate.ToLayout());
    }
    [Fact]
    public async Task ProfileWritesValidateConfigurationAndDeriveAuditFromAuthenticatedAccount()
    {
        var repo = Substitute.For<IStatementProfileRepository>();
        var accounts = Substitute.For<IBankAccountRepository>();
        var current = Substitute.For<ICurrentAccount>();
        var community = Guid.NewGuid(); var account = Guid.NewGuid(); var user = Guid.NewGuid();
        current.UserId.Returns(user);
        var service = new StatementProfileService(repo, accounts, current, new Clock());
        var input = new StatementProfileInput(Guid.NewGuid(), " Monthly CSV ", Valid);
        Assert.Equal(Failure.NotFound, (await service.CreateAsync(community, account, input, default)).Error);
        accounts.GetAsync(community, account, user, default).Returns(new AccountDetails(account, "Test", "EUR"));
        Assert.Equal(Failure.Invalid, (await service.CreateAsync(community, account, input with { Mapping = null }, default)).Error);
        Assert.Equal(Failure.Invalid, (await service.CreateAsync(community, account, input with { Mapping = Valid with { CurrencyColumn = 2 } }, default)).Error);
        Assert.Equal(Failure.Invalid, (await service.CreateAsync(community, account, input with { Name = " " }, default)).Error);
        await repo.DidNotReceive().CreateAsync(Arg.Any<StatementImportProfile>(), default);
        repo.CreateAsync(Arg.Any<StatementImportProfile>(), default).Returns(new FinancialWrite<StatementProfileDetails>(FinancialWriteStatus.Written,
            new(input.RequestId, "Monthly CSV", Valid, "EUR", 1, user, Clock.Now)));
        Assert.Null((await service.CreateAsync(community, account, input, default)).Error);
        await repo.Received().CreateAsync(Arg.Is<StatementImportProfile>(p => p.CommunityId == community && p.AccountId == account && p.Id == input.RequestId &&
            p.Name == "Monthly CSV" && p.CreatedByUserId == user && p.CreatedAt == Clock.Now && p.Currency == "EUR" && p.FormatVersion == 1), default);
        repo.CreateAsync(Arg.Any<StatementImportProfile>(), default).Returns(new FinancialWrite<StatementProfileDetails>(FinancialWriteStatus.DuplicateName));
        Assert.Equal(Failure.Invalid, (await service.CreateAsync(community, account, input, default)).Error);
        repo.CreateAsync(Arg.Any<StatementImportProfile>(), default).Returns(new FinancialWrite<StatementProfileDetails>(FinancialWriteStatus.Conflict));
        Assert.Equal(Failure.Conflict, (await service.CreateAsync(community, account, input, default)).Error);
        current.UserId.Returns((Guid?)null);
        Assert.Equal(Failure.NotFound, (await service.GetAsync(community, account, input.RequestId, default)).Error);
    }
    private sealed class Clock : TimeProvider
    {
        public static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
