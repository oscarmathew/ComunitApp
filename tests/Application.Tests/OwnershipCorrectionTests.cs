using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Application.Ownerships;
using ComunitApp.Application.Properties;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Ownerships;
using NSubstitute;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class OwnershipCorrectionTests
{
    private static readonly DateOnly Start = new(2025, 1, 1);
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void SupersedingPreservesOriginalDataAndPreventsFurtherFinalization()
    {
        var actor = Guid.NewGuid();
        var original = new Ownership(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Start, actor, Now);
        var person = original.PersonId;
        original.Supersede();
        Assert.True(original.IsSuperseded);
        Assert.Equal(person, original.PersonId); Assert.Equal(Start, original.ValidFrom);
        Assert.Null(original.ValidTo); Assert.Equal(Now, original.CreatedAt);
        Assert.Throws<DomainRuleException>(() => original.Supersede());
        Assert.Throws<DomainRuleException>(() => original.End(Start, actor, Now));
        Assert.False(OwnershipCorrection.ValidReason("  "));
        Assert.False(OwnershipCorrection.ValidReason(new string('x', 1001)));
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("Valid reason", 0)]
    public void CorrectionRequiresReasonAndValidVersion(string reason, long version)
    {
        Assert.False(new CorrectOwnershipInputValidator().Validate(new CorrectOwnershipInput(Guid.NewGuid(), Start, null, reason, version)).IsValid);
    }

    [Fact]
    public async Task ServiceRejectsInaccessibleStaleAndUnchangedCorrections()
    {
        var repository = Substitute.For<IOwnershipRepository>(); var current = Substitute.For<ICurrentAccount>();
        var actor = Guid.NewGuid(); var community = Guid.NewGuid(); var property = Guid.NewGuid(); var id = Guid.NewGuid(); var person = Guid.NewGuid();
        current.UserId.Returns(actor);
        var service = new OwnershipService(repository, Substitute.For<IPropertyRepository>(), Substitute.For<ICommunityAccessPolicy>(), current, TimeProvider.System);
        var input = new CorrectOwnershipInput(person, Start, null, "Correct date", 1);
        Assert.Equal(Failure.NotFound, (await service.CorrectAsync(community, property, id, input, default)).Error);
        repository.GetAsAdministratorAsync(community, property, id, actor, default).Returns(new OwnershipDetails(id, property, person, "Original", Start, null, 2, actor, Now, null, null));
        Assert.Equal(Failure.Conflict, (await service.CorrectAsync(community, property, id, input, default)).Error);
        Assert.Equal(Failure.Invalid, (await service.CorrectAsync(community, property, id, input with { Version = 2 }, default)).Error);
        await repository.DidNotReceive().CorrectAsAdministratorAsync(Arg.Any<Ownership>(), Arg.Any<Guid>(), Arg.Any<long>(), Arg.Any<string>(), actor, default);
    }

    [Fact]
    public async Task CorrectionDerivesReplacementActorAndAuditTimeFromCurrentAccount()
    {
        var repository = Substitute.For<IOwnershipRepository>(); var current = Substitute.For<ICurrentAccount>();
        var actor = Guid.NewGuid(); var community = Guid.NewGuid(); var property = Guid.NewGuid(); var id = Guid.NewGuid(); var person = Guid.NewGuid();
        current.UserId.Returns(actor);
        repository.GetAsAdministratorAsync(community, property, id, actor, default).Returns(new OwnershipDetails(id, property, person, "Original", Start, null, 1, actor, Now, null, null));
        repository.CorrectAsAdministratorAsync(Arg.Any<Ownership>(), id, 1, "Correct start", actor, default).Returns(WriteStatus.Updated);
        var service = new OwnershipService(repository, Substitute.For<IPropertyRepository>(), Substitute.For<ICommunityAccessPolicy>(), current, new FixedTime());
        Assert.Null((await service.CorrectAsync(community, property, id, new(person, Start.AddDays(1), Start.AddDays(2), "Correct start", 1), default)).Error);
        await repository.Received().CorrectAsAdministratorAsync(Arg.Is<Ownership>(item => item.CommunityId == community && item.PropertyId == property &&
            item.PersonId == person && item.ValidFrom == Start.AddDays(1) && item.ValidTo == Start.AddDays(2) && item.CreatedAt == Now && item.CreatedByUserId == actor), id, 1, "Correct start", actor, default);
    }

    private sealed class FixedTime : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
}
