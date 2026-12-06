using ComunitApp.Application.Common;
using ComunitApp.Application.Coefficients;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Coefficients;
using ComunitApp.Domain.Communities;
using NSubstitute;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class CoefficientPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);
    [Fact]
    public void RevisionRequiresDefinedModelReasonVersionAndUtcInstant()
    {
        Assert.Throws<DomainRuleException>(() => new CoefficientPolicyRevision(Guid.NewGuid(), Guid.NewGuid(), 0, CoefficientModel.Percentage, "Setup", Guid.NewGuid(), Now));
        Assert.Throws<DomainRuleException>(() => new CoefficientPolicyRevision(Guid.NewGuid(), Guid.NewGuid(), 1, (CoefficientModel)99, "Setup", Guid.NewGuid(), Now));
        Assert.Throws<DomainRuleException>(() => new CoefficientPolicyRevision(Guid.NewGuid(), Guid.NewGuid(), 1, CoefficientModel.Percentage, "  ", Guid.NewGuid(), Now));
        Assert.False(new CoefficientPolicyInputValidator().Validate(new CoefficientPolicyInput("0", "Setup", 0)).IsValid);
        Assert.False(new CoefficientPolicyInputValidator().Validate(new CoefficientPolicyInput("Percentage", "Setup", -1)).IsValid);
    }

    [Fact]
    public async Task InitialExplicitConfigurationUsesDefaultVersionAndAuthenticatedAudit()
    {
        var repository = Substitute.For<ICoefficientPolicyRepository>(); var current = Substitute.For<ICurrentAccount>();
        var community = Guid.NewGuid(); var user = Guid.NewGuid(); current.UserId.Returns(user);
        repository.GetAsAdministratorAsync(community, user, default).Returns(new CoefficientPolicyState("Percentage", 0, null, null));
        repository.AppendAsAdministratorAsync(Arg.Any<CoefficientPolicyRevision>(), 0, user, default).Returns(WriteStatus.Updated);
        var service = new CoefficientPolicyService(repository, Substitute.For<ICommunityAccessPolicy>(), current, new FixedTime());
        Assert.Null((await service.ChangeAsync(community, new("Percentage", "Initial setup", 0), default)).Error);
        await repository.Received().AppendAsAdministratorAsync(Arg.Is<CoefficientPolicyRevision>(item => item.CommunityId == community &&
            item.Version == 1 && item.Model == CoefficientModel.Percentage && item.EffectiveFrom == Now && item.ChangedByUserId == user), 0, user, default);
    }

    [Fact]
    public async Task UnavailableStaleAndUnchangedPolicyCannotBeWritten()
    {
        var repository = Substitute.For<ICoefficientPolicyRepository>(); var current = Substitute.For<ICurrentAccount>();
        var community = Guid.NewGuid(); var user = Guid.NewGuid(); current.UserId.Returns(user);
        var service = new CoefficientPolicyService(repository, Substitute.For<ICommunityAccessPolicy>(), current, new FixedTime());
        Assert.Equal(Failure.NotFound, (await service.ChangeAsync(community, new("RelativeWeight", "Change", 0), default)).Error);
        repository.GetAsAdministratorAsync(community, user, default).Returns(new CoefficientPolicyState("Percentage", 1, Now, "Initial"));
        Assert.Equal(Failure.Conflict, (await service.ChangeAsync(community, new("RelativeWeight", "Stale", 0), default)).Error);
        Assert.Equal(Failure.Invalid, (await service.ChangeAsync(community, new("Percentage", "No change", 1), default)).Error);
        await repository.DidNotReceive().AppendAsAdministratorAsync(Arg.Any<CoefficientPolicyRevision>(), Arg.Any<long>(), user, default);
    }
    private sealed class FixedTime : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
}
