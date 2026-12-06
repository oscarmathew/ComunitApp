using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Application.People;
using NSubstitute;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class PersonOwnershipTests
{
    [Fact]
    public async Task InaccessiblePersonDoesNotTriggerOwnershipLookup()
    {
        var reader = Substitute.For<IPersonOwnershipReader>(); var people = Substitute.For<IPersonRepository>();
        var current = Substitute.For<ICurrentAccount>(); current.UserId.Returns(Guid.NewGuid());
        var service = new PersonOwnershipService(reader, people, current);
        Assert.Equal(Failure.NotFound, (await service.ListAsync(Guid.NewGuid(), Guid.NewGuid(), new(), default)).Error);
        await reader.DidNotReceive().ListAsAdministratorAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<PageQuery>(), default);
    }

    [Fact]
    public async Task ValidatesPagingAndReturnsAuthorizedPersonHistory()
    {
        var reader = Substitute.For<IPersonOwnershipReader>(); var people = Substitute.For<IPersonRepository>();
        var current = Substitute.For<ICurrentAccount>(); var user = Guid.NewGuid(); current.UserId.Returns(user);
        var community = Guid.NewGuid(); var person = Guid.NewGuid();
        people.GetAsAdministratorAsync(community, person, user, default).Returns(new PersonDetails(person, "Person", null, 1));
        var service = new PersonOwnershipService(reader, people, current);
        Assert.Equal(Failure.Invalid, (await service.ListAsync(community, person, new(0), default)).Error);
        reader.ListAsAdministratorAsync(community, person, user, Arg.Any<PageQuery>(), default).Returns(new[] {
            new PersonOwnershipDetails(Guid.NewGuid(), Guid.NewGuid(), "Flat", "Residential", new(2025, 1, 1), null, false),
        });
        Assert.Single((await service.ListAsync(community, person, new(), default)).Value!);
    }
}
