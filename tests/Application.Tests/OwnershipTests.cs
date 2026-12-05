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

public sealed class OwnershipTests
{
    private static readonly DateOnly Start = new(2026, 1, 1);
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void OwnershipPreservesHistoryAndRejectsInvalidOrRepeatedClosure()
    {
        var user = Guid.NewGuid();
        var ownership = new Ownership(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Start, user, Now);
        Assert.Throws<DomainRuleException>(() => ownership.End(Start.AddDays(-1), user, Now));
        Assert.Null(ownership.ValidTo);
        Assert.Null(ownership.EndedByUserId);
        Assert.Throws<DomainRuleException>(() => ownership.End(Start, user, Now.AddSeconds(-1)));
        ownership.End(Start, user, Now.AddMinutes(1));
        Assert.Equal(Start, ownership.ValidTo);
        Assert.Equal(Now, ownership.CreatedAt);
        Assert.Equal(user, ownership.CreatedByUserId);
        Assert.Equal(Now.AddMinutes(1), ownership.EndedAt);
        Assert.Throws<DomainRuleException>(() => ownership.End(Start.AddDays(1), user, Now.AddMinutes(2)));
        Assert.Equal(Start, ownership.ValidTo);
    }

    [Fact]
    public void ValidationRequiresPersonDateAndVersion()
    {
        Assert.False(new OwnershipInputValidator().Validate(new OwnershipInput(Guid.Empty, default)).IsValid);
        Assert.False(new EndOwnershipInputValidator().Validate(new EndOwnershipInput(Start, 0)).IsValid);
        Assert.False(new EndOwnershipInputValidator().Validate(new EndOwnershipInput(Start, long.MaxValue)).IsValid);
        Assert.True(new OwnershipInputValidator().Validate(new OwnershipInput(Guid.NewGuid(), Start)).IsValid);
        Assert.True(new OwnershipInputValidator().Validate(new OwnershipInput(Guid.NewGuid(), Start, Start)).IsValid);
        Assert.False(new OwnershipInputValidator().Validate(new OwnershipInput(Guid.NewGuid(), Start, Start.AddDays(-1))).IsValid);
    }

    [Fact]
    public async Task MemberCannotListOrCreateOwnerships()
    {
        var current = Substitute.For<ICurrentAccount>(); current.UserId.Returns(Guid.NewGuid());
        var repository = Substitute.For<IOwnershipRepository>();
        var service = new OwnershipService(repository, Substitute.For<IPropertyRepository>(),
            Substitute.For<ICommunityAccessPolicy>(), current, new FixedTime());
        Assert.Equal(Failure.NotFound, (await service.ListAsync(Guid.NewGuid(), Guid.NewGuid(), new(), default)).Error);
        Assert.Equal(Failure.NotFound, (await service.CreateAsync(Guid.NewGuid(), Guid.NewGuid(), new(Guid.NewGuid(), Start), default)).Error);
        await repository.DidNotReceive().AddAsAdministratorAsync(Arg.Any<Ownership>(), Arg.Any<Guid>(), default);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RegistrationUsesAuthenticatedActorAndControlledTime(bool historical)
    {
        var current = Substitute.For<ICurrentAccount>(); var user = Guid.NewGuid(); current.UserId.Returns(user);
        var community = Guid.NewGuid(); var property = Guid.NewGuid(); var person = Guid.NewGuid();
        var repository = Substitute.For<IOwnershipRepository>();
        repository.AddAsAdministratorAsync(Arg.Any<Ownership>(), user, default).Returns(WriteStatus.Updated);
        var access = Substitute.For<ICommunityAccessPolicy>(); access.CanAdministerAsync(community, default).Returns(true);
        var properties = Substitute.For<IPropertyRepository>();
        properties.GetAsync(community, property, default).Returns(new PropertyDetails(property, "Flat", "Residential"));
        var service = new OwnershipService(repository, properties, access, current, new FixedTime());
        DateOnly? validTo = historical ? Start.AddMonths(1) : null;
        Assert.Null((await service.CreateAsync(community, property, new(person, Start, validTo), default)).Error);
        await repository.Received().AddAsAdministratorAsync(Arg.Is<Ownership>(item => item.CommunityId == community &&
            item.PropertyId == property && item.PersonId == person && item.CreatedAt == Now && item.CreatedByUserId == user &&
            item.ValidTo == validTo && item.EndedByUserId == (historical ? user : (Guid?)null) &&
            item.EndedAt == (historical ? Now : (DateTimeOffset?)null)), user, default);
    }

    [Fact]
    public async Task ClosureChecksDatesAndMapsConcurrentConflict()
    {
        var current = Substitute.For<ICurrentAccount>(); var user = Guid.NewGuid(); current.UserId.Returns(user);
        var community = Guid.NewGuid(); var property = Guid.NewGuid(); var id = Guid.NewGuid();
        var repository = Substitute.For<IOwnershipRepository>();
        repository.GetAsAdministratorAsync(community, property, id, user, default).Returns(
            new OwnershipDetails(id, property, Guid.NewGuid(), "Person", Start, null, 1, user, Now, null, null));
        var service = new OwnershipService(repository, Substitute.For<IPropertyRepository>(), Substitute.For<ICommunityAccessPolicy>(), current, new FixedTime());
        Assert.Equal(Failure.Invalid, (await service.EndAsync(community, property, id, new(Start.AddDays(-1)), default)).Error);
        await repository.DidNotReceive().EndAsAdministratorAsync(community, property, id, user, Arg.Any<EndOwnershipInput>(), Now, default);
        repository.EndAsAdministratorAsync(community, property, id, user, Arg.Any<EndOwnershipInput>(), Now, default).Returns(WriteStatus.Conflict);
        Assert.Equal(Failure.Conflict, (await service.EndAsync(community, property, id, new(Start), default)).Error);
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
