using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Properties;
using ComunitApp.Application.Identity;
using ComunitApp.Application.Invitations;
using ComunitApp.Domain.Communities;
using NSubstitute;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class UseCaseTests
{
    private readonly ICurrentAccount current = Substitute.For<ICurrentAccount>();
    private readonly ICommunityRepository communities = Substitute.For<ICommunityRepository>();
    private readonly IPropertyRepository properties = Substitute.For<IPropertyRepository>();
    private readonly IInvitationRepository invitations = Substitute.For<IInvitationRepository>();
    private readonly IInvitationAccounts accounts = Substitute.For<IInvitationAccounts>();
    private readonly IInvitationTokens tokens = Substitute.For<IInvitationTokens>();
    private readonly IApplicationTransaction transaction = Substitute.For<IApplicationTransaction>();
    private readonly Guid communityId = Guid.NewGuid();
    private readonly Guid personId = Guid.NewGuid();
    private readonly ICommunityUserRepository communityUsers = Substitute.For<ICommunityUserRepository>();
    private readonly Guid userId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    public UseCaseTests()
    {
        current.UserId.Returns(userId);
        current.GetAsync(default).Returns(new Account(userId, false));
        invitations.BeginAsync(communityId, default).Returns(transaction);
        communityUsers.GetAsync(communityId, personId, userId, default).Returns(new CommunityUserDetails(personId, "Person", "person@example.test", null, null, false, false, 0, null, null, null, null, false));
        tokens.Hash(Arg.Any<string>()).Returns(new string('B', 64));
        tokens.Create().Returns(new string('A', 64));
        invitations.AddAsAdministratorAsync(Arg.Any<CommunityInvitation>(), Arg.Any<DateTimeOffset>(), default).Returns(true);
    }

    [Fact]
    public async Task GlobalVisibilityDoesNotGrantCommunityEditing()
    {
        current.GetAsync(default).Returns(new Account(userId, true));
        var service = new CommunityService(communities, current);
        var result = await service.UpdateAsync(communityId, new("Example", "Europe/Madrid"), default);
        Assert.Equal(Failure.NotFound, result.Error);
        await communities.Received().UpdateAsAdministratorAsync(communityId, userId,
            new CommunityInput("Example", "Europe/Madrid"), default);
    }

    [Fact]
    public async Task OnlyGlobalAdministratorCanCreateCommunity()
    {
        var service = new CommunityService(communities, current);
        var denied = await service.CreateAsync(new("Example", "Europe/Madrid"), default);
        Assert.Equal(Failure.Forbidden, denied.Error);
        await communities.DidNotReceive().AddAsync(Arg.Any<Community>(), Arg.Any<CommunitySetup>(), default);
        current.GetAsync(default).Returns(new Account(userId, true));
        var created = await service.CreateAsync(new(" Example ", "Europe/Madrid"), default);
        Assert.Null(created.Error);
        Assert.Equal("Example", created.Value!.Name);
        await communities.Received().AddAsync(Arg.Is<Community>(item => item.Name == "Example"),
            Arg.Is<CommunitySetup>(setup => setup.Status == CommunitySetupStatus.Configuring && setup.CurrentStep == "general"), default);
    }

    [Theory]
    [InlineData("", "Europe/Madrid")]
    [InlineData("Example", "invalid/zone")]
    public async Task InvalidCommunityNeverReachesPersistence(string name, string zone)
    {
        current.GetAsync(default).Returns(new Account(userId, true));
        var result = await new CommunityService(communities, current).CreateAsync(new(name, zone), default);
        Assert.Equal(Failure.Invalid, result.Error);
        await communities.DidNotReceive().AddAsync(Arg.Any<Community>(), Arg.Any<CommunitySetup>(), default);
    }

    [Fact]
    public async Task InaccessibleCommunityNeverLoadsProperties()
    {
        var result = await new PropertyService(properties, new CommunityAccessPolicy(communities, current), current, TimeProvider.System).ListAsync(communityId, default);
        Assert.Equal(Failure.NotFound, result.Error);
        await properties.DidNotReceive().ListAsync(Arg.Any<Guid>(), default);
    }

    [Fact]
    public async Task PropertyCreationRequiresLocalAdministration()
    {
        var service = new PropertyService(properties, new CommunityAccessPolicy(communities, current), current, TimeProvider.System);
        var denied = await service.CreateAsync(communityId, new("Flat", "Residential"), default);
        Assert.Equal(Failure.NotFound, denied.Error);
        await properties.DidNotReceive().AddAsAdministratorAsync(Arg.Any<Property>(), userId, default);
        communities.IsAdministratorAsync(communityId, userId, default).Returns(true);
        properties.AddAsAdministratorAsync(Arg.Any<Property>(), userId, default).Returns(PropertyWriteStatus.Updated);
        var created = await service.CreateAsync(communityId, new(" Flat ", "Residential"), default);
        Assert.Null(created.Error);
        await properties.Received().AddAsAdministratorAsync(Arg.Is<Property>(item =>
            item.CommunityId == communityId && item.Name == "Flat"), userId, default);
    }

    [Fact]
    public async Task PropertyUpdateCarriesBothTenantAndActorToAtomicWrite()
    {
        var id = Guid.NewGuid();
        var input = new PropertyInput("Flat", "Commercial");
        var result = await new PropertyService(properties, new CommunityAccessPolicy(communities, current), current, TimeProvider.System)
            .UpdateAsync(communityId, id, input, default);
        Assert.Equal(Failure.NotFound, result.Error);
        await properties.Received().UpdateAsAdministratorAsync(communityId, id, userId, input, default);
    }

    private InvitationService InvitationService() =>
        new(invitations, accounts, new CommunityAccessPolicy(communities, current), current, tokens, new FixedClock(now), communityUsers);

    private CommunityInvitation Invitation() => new(Guid.NewGuid(), communityId, userId, personId,
        "person@example.test", new string('B', 64), now.AddDays(1));

    [Fact]
    public async Task InvitationUsesInjectedClockAndOnlyStoresHash()
    {
        communities.IsAdministratorAsync(communityId, userId, default).Returns(true);
        var result = await InvitationService().IssueAsync(communityId, personId, " person@example.test ", default);
        Assert.Equal(now.AddDays(3), result.Value!.ExpiresAt);
        await invitations.Received().AddAsAdministratorAsync(Arg.Is<CommunityInvitation>(item =>
            item.TokenHash == new string('B', 64) && item.Email == "person@example.test" &&
            item.ExpiresAt == now.AddDays(3)), now, default);
    }

    [Fact]
    public async Task InvitationRequiresLocalAdministrator()
    {
        var result = await InvitationService().IssueAsync(communityId, personId, "person@example.test", default);
        Assert.Equal(Failure.Forbidden, result.Error);
        await invitations.DidNotReceive().AddAsAdministratorAsync(Arg.Any<CommunityInvitation>(), Arg.Any<DateTimeOffset>(), default);
    }

    [Fact]
    public async Task ExpiredOrRevokedInvitationDoesNotBeginTransaction()
    {
        var result = await InvitationService().AcceptAsync(new string('A', 64), "password", default);
        Assert.Equal(Failure.NotFound, result.Error);
        await invitations.Received().FindEligibleAsync(new string('B', 64), now, default);
        await invitations.DidNotReceive().BeginAsync(communityId, default);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public async Task ExpirationBoundaryIsRejectedBeforeAccountLookup(int seconds)
    {
        var invitation = new CommunityInvitation(Guid.NewGuid(), communityId, userId, personId, "person@example.test", new string('B', 64), now.AddSeconds(seconds));
        invitations.FindEligibleAsync(new string('B', 64), now, default).Returns(invitation);
        var result = await InvitationService().AcceptAsync(new string('A', 64), "password", default);
        Assert.Equal(Failure.NotFound, result.Error);
        await accounts.DidNotReceive().FindByEmailAsync(Arg.Any<string>(), default);
    }

    [Fact]
    public void AcceptedInvitationCannotBeAcceptedAgain()
    {
        var invitation = Invitation();
        Assert.True(invitation.CanBeAcceptedAt(now));
        invitation.Accept(now);
        Assert.False(invitation.CanBeAcceptedAt(now));
    }

    [Fact]
    public async Task ExistingAccountRequiresMatchingSession()
    {
        invitations.FindEligibleAsync(new string('B', 64), now, default).Returns(Invitation());
        accounts.FindByEmailAsync("person@example.test", default).Returns(Guid.NewGuid());
        var result = await InvitationService().AcceptAsync(new string('A', 64), null, default);
        Assert.Equal(Failure.Forbidden, result.Error);
        await invitations.DidNotReceive().BeginAsync(communityId, default);
    }

    [Fact]
    public async Task ConcurrentConsumptionDoesNotCreateAccount()
    {
        invitations.FindEligibleAsync(new string('B', 64), now, default).Returns(Invitation());
        var result = await InvitationService().AcceptAsync(new string('A', 64), "password", default);
        Assert.Equal(Failure.NotFound, result.Error);
        await accounts.DidNotReceive().CreateAsync(Arg.Any<string>(), Arg.Any<string>(), default);
        await transaction.DidNotReceive().CommitAsync(default);
        await transaction.Received().DisposeAsync();
    }

    [Fact]
    public async Task InvalidPasswordDisposesTransactionWithoutCommitting()
    {
        invitations.FindEligibleAsync(new string('B', 64), now, default).Returns(Invitation());
        invitations.ConsumeEligibleAsync(new string('B', 64), now, default).Returns(true);
        accounts.CreateAsync("person@example.test", "weak", default).Returns(new AccountCreation(null, ["Weak password"]));
        var result = await InvitationService().AcceptAsync(new string('A', 64), "weak", default);
        Assert.Equal(Failure.Invalid, result.Error);
        Assert.Equal("Weak password", result.ValidationErrors!["account"][0]);
        await transaction.DidNotReceive().CommitAsync(default);
        await transaction.Received().DisposeAsync();
    }

    [Fact]
    public async Task AcceptanceAddsMembershipBeforeCommit()
    {
        invitations.FindEligibleAsync(new string('B', 64), now, default).Returns(Invitation());
        invitations.ConsumeEligibleAsync(new string('B', 64), now, default).Returns(true);
        accounts.CreateAsync("person@example.test", "strong", default).Returns(new AccountCreation(userId, []));
        var result = await InvitationService().AcceptAsync(new string('A', 64), "strong", default);
        Assert.Null(result.Error);
        Received.InOrder(() =>
        {
            invitations.EnsureMembershipAsync(Arg.Is<CommunityInvitation>(i => i.PersonId == personId), userId, now, default);
            transaction.CommitAsync(default);
        });
    }

    [Fact]
    public async Task InvalidCredentialsDoNotCallIdentity()
    {
        var sessions = Substitute.For<IAccountSessions>();
        var result = await new SessionService(sessions).LoginAsync("", "", default);
        Assert.Equal(Failure.Invalid, result.Error);
        await sessions.DidNotReceive().SignInAsync(Arg.Any<string>(), Arg.Any<string>(), default);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
