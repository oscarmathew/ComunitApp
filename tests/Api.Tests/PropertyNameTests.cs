using ComunitApp.Application.Properties;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class PropertyNameTests
{
    [PostgresFact]
    public async Task ReservesNamesPerCommunityAndPreservesLegacyDuplicates()
    {
        await using var fixture = await ContractDatabase.CreateAsync("20261211150000_LinkInstallmentReceipts");
        await using var db = fixture.Context();
        var migrator = db.GetService<IMigrator>();
        var community = Guid.NewGuid();
        var other = Guid.NewGuid();
        var actor = Guid.NewGuid();
        db.Users.Add(new ApplicationUser { Id = actor });
        db.Communities.AddRange(new Community(community, "A", "UTC"), new Community(other, "B", "UTC"));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, actor, true),
            MembershipFixtures.Create(db, other, actor, true));
        var first = new Property(community, Guid.NewGuid(), "Local 1", PropertyKind.Commercial);
        var second = new Property(community, Guid.NewGuid(), "local 1", PropertyKind.Commercial);
        db.Properties.AddRange(first, second);
        await db.SaveChangesAsync();
        await migrator.MigrateAsync();

        var repository = new PropertyRepository(db);
        Task<PropertyWriteStatus> Add(Guid id, string name) =>
            repository.AddAsAdministratorAsync(new Property(id, Guid.NewGuid(), name, PropertyKind.Commercial), actor, default);
        Assert.Equal(2, (await repository.ListAsync(community, default)).Count);
        Assert.Equal(PropertyWriteStatus.DuplicateName, await Add(community, " LOCAL 1 "));
        Assert.Equal(PropertyWriteStatus.Updated, await Add(other, "Local 1"));
        Assert.Equal(PropertyWriteStatus.Updated, await repository.UpdateAsAdministratorAsync(
            community, first.Id, actor, new("LOCAL 1", "Commercial"), default));
        Assert.Equal(PropertyWriteStatus.Updated, await repository.UpdateAsAdministratorAsync(
            community, second.Id, actor, new("Local 2", "Commercial"), default));
        Assert.Equal(PropertyWriteStatus.DuplicateName, await repository.UpdateAsAdministratorAsync(
            community, first.Id, actor, new("Local 2", "Commercial", 2), default));
        Assert.Equal(2, (await repository.GetAsync(community, first.Id, default))!.Version);
        Assert.Equal(PropertyWriteStatus.DuplicateName, await Add(community, "Local 1"));

        async Task<PropertyWriteStatus> ConcurrentCreate()
        {
            await using var connection = fixture.Context();
            return await new PropertyRepository(connection).AddAsAdministratorAsync(
                new Property(community, Guid.NewGuid(), "Local 3", PropertyKind.Commercial), actor, default);
        }
        var results = await Task.WhenAll(ConcurrentCreate(), ConcurrentCreate());
        Assert.Single(results, status => status == PropertyWriteStatus.Updated);
        Assert.Single(results, status => status == PropertyWriteStatus.DuplicateName);
    }
}
