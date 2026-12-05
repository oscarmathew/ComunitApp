using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using NSubstitute;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class AdministratorTests
{
    [Fact]
    public async Task FirstAccountRequiresVerifiedOwnershipAndEmptyDatabase()
    {
        var store = Substitute.For<IAdministratorStore>();
        var transaction = Substitute.For<IApplicationTransaction>();
        store.BeginSerializedAsync(default).Returns(transaction);
        var input = new AdministratorInput("first@example.test", "global", null, true, false, "password");
        await Assert.ThrowsAsync<InvalidOperationException>(() => new AdministratorService(store).RunAsync(input, default));
        await store.DidNotReceive().CreateConfirmedAsync(Arg.Any<string>(), Arg.Any<string>(), default);
        await transaction.DidNotReceive().CommitAsync(default);
        await transaction.Received().DisposeAsync();
    }

    [Fact]
    public async Task ExistingUsersPreventFirstAccountCreation()
    {
        var store = Substitute.For<IAdministratorStore>();
        store.BeginSerializedAsync(default).Returns(Substitute.For<IApplicationTransaction>());
        store.AnyAccountsAsync(default).Returns(true);
        var input = new AdministratorInput("first@example.test", "global", null, true, true, "password");
        await Assert.ThrowsAsync<InvalidOperationException>(() => new AdministratorService(store).RunAsync(input, default));
        await store.DidNotReceive().CreateConfirmedAsync(Arg.Any<string>(), Arg.Any<string>(), default);
    }

    [Fact]
    public async Task ConfirmedAccountReceivesOnlyRequestedLocalAdministration()
    {
        var store = Substitute.For<IAdministratorStore>();
        var transaction = Substitute.For<IApplicationTransaction>();
        store.BeginSerializedAsync(default).Returns(transaction);
        var userId = Guid.NewGuid();
        var communityId = Guid.NewGuid();
        store.FindAsync("local@example.test", default).Returns(new SetupAccount(userId, true));
        await new AdministratorService(store).RunAsync(
            new("local@example.test", null, communityId, false, false, null), default);
        await store.Received().AssignLocalAsync(userId, communityId, default);
        await store.DidNotReceive().AssignGlobalAsync(Arg.Any<Guid>(), default);
        await transaction.Received().CommitAsync(default);
    }

    [Fact]
    public void ApplicationReferencesOnlyDomainAndRuntimeAssemblies()
    {
        var references = typeof(AdministratorService).Assembly.GetReferencedAssemblies();
        Assert.DoesNotContain(references, reference =>
            reference.Name!.StartsWith("Microsoft.EntityFrameworkCore") ||
            reference.Name.StartsWith("Microsoft.AspNetCore") ||
            reference.Name.StartsWith("Npgsql") ||
            reference.Name == "ComunitApp.Infrastructure" || reference.Name == "ComunitApp.Api");
    }
}
