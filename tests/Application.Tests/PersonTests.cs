using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Application.People;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.People;
using NSubstitute;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class PersonTests
{
    [Fact]
    public void PersonSupportsOptionalEmailAndProtectsInvariants()
    {
        var person = new Person(Guid.NewGuid(), Guid.NewGuid(), " Example ", null);
        Assert.Equal("Example", person.Name);
        Assert.Null(person.Email);
        Assert.Throws<DomainRuleException>(() => person.ChangeDetails("Changed", "invalid"));
        Assert.Equal("Example", person.Name);
    }

    [Fact]
    public async Task MemberCannotListOrCreatePeople()
    {
        var current = Substitute.For<ICurrentAccount>();
        current.UserId.Returns(Guid.NewGuid());
        var access = Substitute.For<ICommunityAccessPolicy>();
        var repository = Substitute.For<IPersonRepository>();
        var service = new PersonService(repository, access, current, TimeProvider.System);
        Assert.Equal(Failure.NotFound, (await service.ListAsync(Guid.NewGuid(), new(), default)).Error);
        Assert.Equal(Failure.NotFound, (await service.CreateAsync(Guid.NewGuid(), new("Name", null), default)).Error);
        await repository.DidNotReceive().AddAsAdministratorAsync(Arg.Any<Person>(), Arg.Any<Guid>(), default);
    }
}
