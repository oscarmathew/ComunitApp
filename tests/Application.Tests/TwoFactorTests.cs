using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using NSubstitute;
using Xunit;
namespace ComunitApp.Application.Tests;

public sealed class TwoFactorTests
{
    private readonly ITwoFactorAccounts accounts = Substitute.For<ITwoFactorAccounts>();
    private readonly ICurrentAccount current = Substitute.For<ICurrentAccount>();
    private readonly Guid user = Guid.NewGuid();

    public TwoFactorTests() => current.UserId.Returns(user);

    [Theory]
    [InlineData("123456", "123456")]
    [InlineData(" 123 456 ", "123456")]
    [InlineData("123-456", "123456")]
    [InlineData("12345", null)]
    [InlineData("abcdef", null)]
    [InlineData(null, null)]
    public void TotpCodesAreNormalizedToSixDigits(string? input, string? expected) =>
        Assert.Equal(expected, TwoFactorCodes.NormalizeTotp(input));

    [Fact]
    public async Task AnonymousCallersAreRejectedWithoutTouchingAccounts()
    {
        current.UserId.Returns((Guid?)null);
        var service = new TwoFactorService(current, accounts);
        Assert.Equal(Failure.Unauthorized, (await service.StatusAsync(default)).Error);
        Assert.Equal(Failure.Unauthorized, (await service.EnableAsync("123456", default)).Error);
        await accounts.DidNotReceiveWithAnyArgs().GetStatusAsync(default, default);
    }

    [Fact]
    public async Task SetupIsRefusedWhileEnabledSoTheKeyCannotBeReplaced()
    {
        accounts.GetStatusAsync(user, default).Returns(new TwoFactorStatus(true, 10, false));
        var result = await new TwoFactorService(current, accounts).BeginSetupAsync(default);
        Assert.Equal(Failure.Conflict, result.Error);
        await accounts.DidNotReceiveWithAnyArgs().ResetAuthenticatorAsync(default, default);
    }

    [Fact]
    public async Task EnableRequiresAValidCodeAndReturnsRecoveryCodes()
    {
        accounts.GetStatusAsync(user, default).Returns(new TwoFactorStatus(false, 0, true));
        var service = new TwoFactorService(current, accounts);
        Assert.Equal(Failure.Invalid, (await service.EnableAsync("12", default)).Error);
        await accounts.DidNotReceiveWithAnyArgs().EnableAsync(default, default!, default);

        accounts.EnableAsync(user, "654321", default).Returns((IReadOnlyList<string>?)null);
        Assert.Equal(Failure.Invalid, (await service.EnableAsync("654321", default)).Error);

        accounts.EnableAsync(user, "123456", default).Returns(new[] { "aaaa-bbbb" });
        var enabled = await service.EnableAsync("123 456", default);
        Assert.Null(enabled.Error);
        Assert.Equal(["aaaa-bbbb"], enabled.Value!.Codes);
    }

    [Fact]
    public async Task RequiredAccountsCannotDisableTwoFactor()
    {
        accounts.GetStatusAsync(user, default).Returns(new TwoFactorStatus(true, 10, true));
        var result = await new TwoFactorService(current, accounts).DisableAsync("secret", default);
        Assert.Equal(Failure.Forbidden, result.Error);
        await accounts.DidNotReceiveWithAnyArgs().DisableAsync(default, default!, default);
    }

    [Fact]
    public async Task OptionalAccountsDisableWithTheirPassword()
    {
        accounts.GetStatusAsync(user, default).Returns(new TwoFactorStatus(true, 10, false));
        var service = new TwoFactorService(current, accounts);
        Assert.Equal(Failure.Invalid, (await service.DisableAsync("wrong", default)).Error);
        accounts.DisableAsync(user, "secret", default).Returns(true);
        Assert.Null((await service.DisableAsync("secret", default)).Error);
    }

    [Fact]
    public async Task LoginReportsPendingSecondFactorAndCompletesWithRecoveryCode()
    {
        var sessions = Substitute.For<IAccountSessions>();
        sessions.SignInAsync("a@example.test", "pw", default).Returns(SignInStatus.TwoFactorRequired);
        var service = new SessionService(sessions);
        var login = await service.LoginAsync("a@example.test", "pw", default);
        Assert.True(login.Value!.TwoFactorRequired);

        Assert.Equal(Failure.Invalid, (await service.CompleteTwoFactorAsync(null, null, default)).Error);
        sessions.SignInWithSecondFactorAsync("abcd-1234", true, default).Returns(true);
        Assert.Null((await service.CompleteTwoFactorAsync(null, " abcd-1234 ", default)).Error);
        Assert.Equal(Failure.Unauthorized, (await service.CompleteTwoFactorAsync("000000", null, default)).Error);
    }
}
