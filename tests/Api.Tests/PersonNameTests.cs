using ComunitApp.Application.Common;
using ComunitApp.Application.People;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.People;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class PersonNameTests
{
    [PostgresFact]
    public async Task PreservesExistingPeopleAndPreventsNewNameCollisions()
    {
        await using var fixture = await ContractDatabase.CreateAsync("20261211160000_ReservePropertyNames");
        await using var db = fixture.Context();
        var community = Guid.NewGuid();
        var other = Guid.NewGuid();
        var actor = Guid.NewGuid();
        db.Users.Add(new ApplicationUser { Id = actor });
        db.Communities.AddRange(new Community(community, "A", "UTC"), new Community(other, "B", "UTC"));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, actor, true),
            MembershipFixtures.Create(db, other, actor, true));
        var first = new Person(community, Guid.NewGuid(), "Veïna Fictícia", null);
        var second = new Person(community, Guid.NewGuid(), "veïna fictícia", null);
        db.People.AddRange(first, second);
        await db.SaveChangesAsync();
        await db.GetService<IMigrator>().MigrateAsync();

        var repository = new PersonRepository(db);
        Task<PersonWriteStatus> Add(Guid id, string name) =>
            repository.AddAsAdministratorAsync(new Person(id, Guid.NewGuid(), name, null), actor, default);
        Assert.NotNull(await repository.GetAsAdministratorAsync(community, first.Id, actor, default));
        Assert.NotNull(await repository.GetAsAdministratorAsync(community, second.Id, actor, default));
        Assert.Equal(PersonWriteStatus.DuplicateName, await Add(community, " VEÏNA Fictícia "));
        Assert.Equal(PersonWriteStatus.Updated, await Add(other, "Veïna Fictícia"));
        Assert.Equal(PersonWriteStatus.Updated, await repository.UpdateAsAdministratorAsync(
            community, second.Id, actor, new("Veïna Exemple", null), default));
        Assert.Equal(PersonWriteStatus.DuplicateName, await repository.UpdateAsAdministratorAsync(
            community, first.Id, actor, new("veïna exemple", "ficticia@example.test"), default));
        Assert.Equal(1, (await repository.GetAsAdministratorAsync(community, first.Id, actor, default))!.Version);
        Assert.Equal(ArchiveStatus.Updated, await repository.SetArchivedAsAdministratorAsync(
            community, first.Id, actor, true, new(1, "Baixa fictícia"), DateTimeOffset.UtcNow, default));
        Assert.Equal(PersonWriteStatus.DuplicateName, await Add(community, "Veïna Fictícia"));

        async Task<PersonWriteStatus> CreateConcurrently()
        {
            await using var connection = fixture.Context();
            return await new PersonRepository(connection).AddAsAdministratorAsync(
                new Person(community, Guid.NewGuid(), "Alta simultània", null), actor, default);
        }
        var results = await Task.WhenAll(CreateConcurrently(), CreateConcurrently());
        Assert.Single(results, status => status == PersonWriteStatus.Updated);
        Assert.Single(results, status => status == PersonWriteStatus.DuplicateName);
    }
}
