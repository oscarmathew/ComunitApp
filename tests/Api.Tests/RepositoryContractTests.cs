using ComunitApp.Domain.People;
using ComunitApp.Application.People;
using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Properties;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class RepositoryContractTests
{
    [PostgresFact]
    public async Task PeopleRequireLocalAdministrationAndProtectVersions()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var communityId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        await using var db = fixture.Context();
        db.Users.AddRange(new ApplicationUser { Id = userId }, new ApplicationUser { Id = memberId });
        db.Communities.AddRange(new Community(communityId, "A", "Europe/Madrid"),
            new Community(otherId, "B", "Europe/Madrid"));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, communityId, userId, true),
            MembershipFixtures.Create(db, communityId, memberId));
        await db.SaveChangesAsync();
        var repository = new PersonRepository(db);
        var person = new Person(communityId, Guid.NewGuid(), "Fictitious owner", null);
        Assert.Equal(PersonWriteStatus.Updated, await repository.AddAsAdministratorAsync(person, userId, default));
        Assert.Equal(PersonWriteStatus.NotFound, await repository.AddAsAdministratorAsync(
            new Person(communityId, Guid.NewGuid(), "Denied", null), memberId, default));
        Assert.Empty(await repository.ListAsAdministratorAsync(communityId, memberId, new(), default));
        Assert.Null(await repository.GetAsAdministratorAsync(otherId, person.Id, userId, default));
        Assert.Null(await repository.GetAsAdministratorAsync(communityId, person.Id, memberId, default));
        Assert.Equal(3, (await repository.ListAsAdministratorAsync(communityId, userId, new(), default)).Count);
        Assert.Equal(PersonWriteStatus.Updated, await repository.UpdateAsAdministratorAsync(
            communityId, person.Id, userId, new("Changed", "person@example.test", 1), default));
        Assert.Equal(PersonWriteStatus.Conflict, await repository.UpdateAsAdministratorAsync(
            communityId, person.Id, userId, new("Stale", null, 1), default));
        Assert.Equal(PersonWriteStatus.NotFound, await repository.UpdateAsAdministratorAsync(
            otherId, person.Id, userId, new("Cross tenant", null, 2), default));
    }

    [PostgresFact]
    public async Task UpgradePreservesExistingPropertiesAndInitializesVersions()
    {
        await using var fixture = await ContractDatabase.CreateAsync("20261205024712_Properties");
        var communityId = Guid.NewGuid();
        var propertyId = Guid.NewGuid();
        await using var db = fixture.Context();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Communities" ("Id", "Name", "TimeZoneId")
            VALUES ({communityId}, 'Legacy community', 'Europe/Madrid')
            """);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Properties" ("CommunityId", "Id", "Name", "Kind")
            VALUES ({communityId}, {propertyId}, 'Legacy property', 'Residential')
            """);
        await db.Database.MigrateAsync();
        var property = await db.Properties.SingleAsync();
        Assert.Equal(propertyId, property.Id);
        Assert.Equal(PropertyKind.Residential, property.Kind);
        Assert.Equal(1, property.Version);
        Assert.Equal(1, (await db.Communities.SingleAsync()).Version);
    }

    [PostgresFact]
    public async Task RepositoriesEnforcePagingVersionsAndAuthorizationUnderConcurrency()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var userId = Guid.NewGuid();
        var communityId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        await using (var seed = fixture.Context())
        {
            seed.Users.Add(new ApplicationUser { Id = userId, UserName = "contract", NormalizedUserName = "CONTRACT" });
            seed.Communities.AddRange(new Community(communityId, "A", "Europe/Madrid"),
                new Community(otherId, "B", "Europe/Madrid"));
            seed.CommunityMemberships.Add(MembershipFixtures.Create(seed, communityId, userId, true));
            await seed.SaveChangesAsync();
        }
        var propertyId = Guid.NewGuid();
        await using (var setup = fixture.Context())
        {
            var repository = new PropertyRepository(setup);
            Assert.Equal(PropertyWriteStatus.Updated, await repository.AddAsAdministratorAsync(
                new Property(communityId, propertyId, "A flat", PropertyKind.Residential), userId, default));
            Assert.Equal(PropertyWriteStatus.NotFound, await repository.AddAsAdministratorAsync(
                new Property(otherId, Guid.NewGuid(), "Forbidden", PropertyKind.Commercial), userId, default));
            Assert.Null(await repository.GetAsync(otherId, propertyId, default));
            var communityRepository = new CommunityRepository(setup);
            Assert.Null(await communityRepository.GetAsync(otherId, userId, false, default));
            Assert.Equal(2, (await communityRepository.ListAsync(userId, true, default, new(1, 100))).Count);
            Assert.Single(await communityRepository.ListAsync(userId, false, default, new(1, 100)));
            var communityWindow = await communityRepository.ListAsync(userId, true, default, new(1, 1, null, "name", true, true));
            Assert.Equal(2, communityWindow.Count);
            Assert.True(string.CompareOrdinal(communityWindow[0].Name, communityWindow[1].Name) > 0);
            Assert.True(PageWindow<CommunitySummary>.From(communityWindow, 1, 1).HasNext);
            var localWindow = await communityRepository.ListAsync(userId, false, default, new(1, 1, null, "name", true, true));
            Assert.Single(localWindow);
            Assert.False(PageWindow<CommunitySummary>.From(localWindow, 1, 1).HasNext);
            for (var index = 0; index < 4; index++)
                Assert.Equal(PropertyWriteStatus.Updated, await repository.AddAsAdministratorAsync(new Property(
                    communityId, Guid.NewGuid(), $"Flat {index}", PropertyKind.Residential), userId, default));
            var first = await repository.ListAsync(communityId, default, new(1, 2));
            var second = await repository.ListAsync(communityId, default, new(2, 2));
            Assert.Equal(2, first.Count);
            Assert.Equal(2, second.Count);
            Assert.Empty(first.Select(item => item.Id).Intersect(second.Select(item => item.Id)));
            Assert.Single(await repository.ListAsync(communityId, default, new(1, 10, "A flat")));
        }

        await using var left = fixture.Context();
        await using var right = fixture.Context();
        var results = await Task.WhenAll(
            new PropertyRepository(left).UpdateAsAdministratorAsync(communityId, propertyId, userId,
                new PropertyInput("Left", "Residential", 1), default),
            new PropertyRepository(right).UpdateAsAdministratorAsync(communityId, propertyId, userId,
                new PropertyInput("Right", "Commercial", 1), default));
        Assert.Single(results, status => status == PropertyWriteStatus.Updated);
        Assert.Single(results, status => status == PropertyWriteStatus.Conflict);

        var communityResults = await Task.WhenAll(
            new CommunityRepository(left).UpdateAsAdministratorAsync(communityId, userId,
                new CommunityInput("Left", "Europe/Madrid", 1), default),
            new CommunityRepository(right).UpdateAsAdministratorAsync(communityId, userId,
                new CommunityInput("Right", "Europe/Madrid", 1), default));
        Assert.Single(communityResults, status => status == WriteStatus.Updated);
        Assert.Single(communityResults, status => status == WriteStatus.Conflict);

        await using (var revoke = fixture.Context())
        {
            var membership = await revoke.CommunityMemberships.SingleAsync();
            membership.RevokeAdministrator();
            await revoke.SaveChangesAsync();
        }
        Assert.Equal(PropertyWriteStatus.NotFound, await new PropertyRepository(left).AddAsAdministratorAsync(
            new Property(communityId, Guid.NewGuid(), "Revoked", PropertyKind.Residential), userId, default));
        Assert.Equal(PropertyWriteStatus.NotFound, await new PropertyRepository(left).UpdateAsAdministratorAsync(
            communityId, propertyId, userId, new("Denied", "Residential", 2), default));
    }

    [PostgresFact]
    public async Task TrackedChangesAlsoRequireTheOriginalVersion()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var id = Guid.NewGuid();
        await using (var seed = fixture.Context())
        {
            seed.Communities.Add(new Community(id, "Original", "Europe/Madrid"));
            await seed.SaveChangesAsync();
        }
        await using var left = fixture.Context();
        await using var right = fixture.Context();
        var first = await left.Communities.SingleAsync();
        var second = await right.Communities.SingleAsync();
        first.Rename("First", "Europe/Madrid");
        second.Rename("Second", "Europe/Madrid");
        await left.SaveChangesAsync();
        Assert.Equal(2, first.Version);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => right.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task InvitationConsumptionIsAtomicAndRollbackAllowsRetry()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var userId = Guid.NewGuid();
        var communityId = Guid.NewGuid();
        var invitePerson = Guid.NewGuid();
        var hash = new string('A', 64);
        var now = DateTimeOffset.UtcNow;
        await using (var seed = fixture.Context())
        {
            seed.Users.Add(new ApplicationUser { Id = userId });
            seed.Communities.Add(new Community(communityId, "Example", "Europe/Madrid"));
            seed.CommunityMemberships.Add(MembershipFixtures.Create(seed, communityId, userId, true));
            seed.People.Add(new Person(communityId, invitePerson, "Invited fixture", null));
            seed.CommunityInvitations.Add(new CommunityInvitation(Guid.NewGuid(), communityId,
                userId, invitePerson, "person@example.test", hash, now.AddDays(1)));
            await seed.SaveChangesAsync();
        }
        await using (var rolledBack = fixture.Context())
        {
            var repository = new InvitationRepository(rolledBack);
            await using var transaction = await repository.BeginAsync(communityId, default);
            Assert.True(await repository.ConsumeEligibleAsync(hash, now, default));
        }
        async Task<bool> ConsumeAsync()
        {
            await using var db = fixture.Context();
            var repository = new InvitationRepository(db);
            await using var transaction = await repository.BeginAsync(communityId, default);
            var consumed = await repository.ConsumeEligibleAsync(hash, now, default);
            if (consumed) await transaction.CommitAsync(default);
            return consumed;
        }
        var results = await Task.WhenAll(ConsumeAsync(), ConsumeAsync());
        Assert.Single(results, result => result);
    }
}

internal sealed class ContractDatabase(string connectionString, string schema) : IAsyncDisposable
{
    public string ConnectionString => new NpgsqlConnectionStringBuilder(connectionString) { SearchPath = schema }.ConnectionString;
    public CommunityDbContext Context() => new(new DbContextOptionsBuilder<CommunityDbContext>()
        .UseNpgsql(ConnectionString).Options);

    public static async Task<ContractDatabase> CreateAsync(string? migration = null)
    {
        var connectionString = Environment.GetEnvironmentVariable(PostgresSessionTests.ConnectionVariable)!;
        var schema = "contract_" + Guid.NewGuid().ToString("N");
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"CREATE SCHEMA {schema}", connection);
        await command.ExecuteNonQueryAsync();
        var fixture = new ContractDatabase(connectionString, schema);
        await using var db = fixture.Context();
        await db.GetService<IMigrator>().MigrateAsync(migration);
        return fixture;
    }

    public async ValueTask DisposeAsync()
    {
        // Each schema has its own connection string and therefore its own pool; release it so idle connections do not exhaust the server.
        await using (var pooled = new NpgsqlConnection(ConnectionString)) NpgsqlConnection.ClearPool(pooled);
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP SCHEMA {schema} CASCADE", connection);
        await command.ExecuteNonQueryAsync();
    }
}
