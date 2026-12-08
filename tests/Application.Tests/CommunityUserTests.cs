using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Communities;
using NSubstitute;
using Xunit;
namespace ComunitApp.Application.Tests;

public sealed class CommunityUserTests
{
    [Fact]
    public void CommunityAccountsRequirePersonIdentifiersAndAuditCannotPretendToBeAnAdministrator()
    {
        Assert.Throws<DomainRuleException>(() => new CommunityMembership(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty));
        Assert.Throws<DomainRuleException>(() => new CommunityInvitation(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, "test@example.test", new string('A', 64), DateTimeOffset.UtcNow));
        Assert.Throws<DomainRuleException>(() => new CommunityAccessAudit(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Membership", 1, "Granted", null, "Administrator", DateTimeOffset.UtcNow, "Test"));
        var member = new CommunityMembership(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var person = member.PersonId; member.ChangeAccess(false, false); Assert.Equal(person, member.PersonId); Assert.False(member.IsEnabled);
    }
    [Fact]
    public async Task ManagementRequiresLocalAdministrationAndReasonsBeforeAnyWrite()
    {
        var repository = Substitute.For<ICommunityUserRepository>(); var access = Substitute.For<ICommunityAccessPolicy>(); var account = Substitute.For<ICurrentAccount>();
        var community = Guid.NewGuid(); var user = Guid.NewGuid(); var person = Guid.NewGuid(); account.UserId.Returns(user);
        var service = new CommunityUserService(repository, access, account, TimeProvider.System);
        Assert.Equal(Failure.NotFound, (await service.ListAsync(community, new(), default)).Error);
        Assert.Equal(Failure.NotFound, (await service.ChangeAsync(community, person, new(1, false, null, "Reason"), default)).Error);
        access.CanAdministerAsync(community, default).Returns(true);
        Assert.Equal(Failure.Invalid, (await service.ChangeAsync(community, person, new(1, false, null, " "), default)).Error);
        Assert.Equal(Failure.Invalid, (await service.ChangeAsync(community, person, new(1, true, true, "Escalation"), default)).Error);
        await repository.DidNotReceive().ChangeAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CommunityUserChange>(), Arg.Any<DateTimeOffset>(), default);
        repository.ChangeAsync(community, person, user, Arg.Any<CommunityUserChange>(), Arg.Any<DateTimeOffset>(), default).Returns(WriteStatus.Updated);
        Assert.Null((await service.ChangeAsync(community, person, new(1, false, null, "Reason"), default)).Error);
    }
    [Fact]
    public async Task CommunityRoleManagementRequiresGlobalAdministrationAndAReason()
    {
        var repository = Substitute.For<ICommunityAdministratorRepository>();
        var account = Substitute.For<ICurrentAccount>(); var user = Guid.NewGuid(); var community = Guid.NewGuid(); var person = Guid.NewGuid();
        account.UserId.Returns(user); account.GetAsync(default).Returns(new Account(user, false));
        var service = new CommunityAdministratorService(repository, account, TimeProvider.System);
        Assert.Equal(Failure.Forbidden, (await service.ChangeAsync(community, person, new(1,true,"Denied"), default)).Error);
        account.GetAsync(default).Returns(new Account(user,true));
        Assert.Equal(Failure.Invalid, (await service.ChangeAsync(community, person, new(1,true," "), default)).Error);
        await repository.DidNotReceive().ChangeAsync(Arg.Any<Guid>(),Arg.Any<Guid>(),Arg.Any<Guid>(),Arg.Any<CommunityAdministratorChange>(),Arg.Any<DateTimeOffset>(),default);
        repository.ChangeAsync(community,person,user,Arg.Any<CommunityAdministratorChange>(),Arg.Any<DateTimeOffset>(),default).Returns(WriteStatus.Updated);
        Assert.Null((await service.ChangeAsync(community, person, new(1,true,"Appointment"), default)).Error);
    }
}
