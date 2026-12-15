using ComunitApp.Application.Common;
using ComunitApp.Application.People;
using ComunitApp.Application.Ownerships;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Ownerships;
using ComunitApp.Domain.People;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class OwnershipRepositoryTests
{
    private static readonly DateOnly Start = new(2025, 1, 1);
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [PostgresFact]
    public async Task ManyToManyOwnershipsPreserveAuditHistoryAndTenantBoundaries()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var ids = await SeedAsync(fixture);
        await using var db = fixture.Context();
        var repository = new OwnershipRepository(db);
        var ownership = new Ownership(ids.Community, Guid.NewGuid(), ids.Property, ids.Person, Start, ids.Admin, Now);
        Assert.Equal(WriteStatus.Updated, await repository.AddAsAdministratorAsync(ownership, ids.Admin, default));
        // Two people may own the same property during the same period.
        Assert.Equal(WriteStatus.Updated, await repository.AddAsAdministratorAsync(new(ids.Community, Guid.NewGuid(), ids.Property,
            ids.OtherPerson, Start, ids.Admin, Now), ids.Admin, default));
        // One person may own multiple properties, including a commercial property.
        Assert.Equal(WriteStatus.Updated, await repository.AddAsAdministratorAsync(new(ids.Community, Guid.NewGuid(), ids.OtherProperty,
            ids.Person, Start, ids.Admin, Now), ids.Admin, default));
        Assert.Equal(2, (await repository.ListAsAdministratorAsync(ids.Community, ids.Property, ids.Admin, new(), default)).Count);
        var reader = (IPersonOwnershipReader)repository;
        var personRows = await reader.ListAsAdministratorAsync(ids.Community, ids.Person, ids.Admin, new(), default);
        Assert.Equal(2, personRows.Count); Assert.Contains(personRows, row => row.PropertyKind == "Residential");
        Assert.Contains(personRows, row => row.PropertyKind == "Commercial");
        Assert.Single(await reader.ListAsAdministratorAsync(ids.Community, ids.Person, ids.Admin, new(Search: "Shop"), default));
        Assert.Empty(await reader.ListAsAdministratorAsync(ids.OtherCommunity, ids.Person, ids.Admin, new(), default));
        Assert.Empty(await reader.ListAsAdministratorAsync(ids.Community, ids.Person, ids.Member, new(), default));
        var personPage1 = Assert.Single(await reader.ListAsAdministratorAsync(ids.Community, ids.Person, ids.Admin, new(1, 1), default));
        var personPage2 = Assert.Single(await reader.ListAsAdministratorAsync(ids.Community, ids.Person, ids.Admin, new(2, 1), default));
        Assert.NotEqual(personPage1.Id, personPage2.Id);

        Assert.Empty(await repository.ListAsAdministratorAsync(ids.Community, ids.Property, ids.Member, new(), default));
        Assert.Null(await repository.GetAsAdministratorAsync(ids.OtherCommunity, ids.Property, ownership.Id, ids.Admin, default));
        Assert.Null(await repository.GetAsAdministratorAsync(ids.Community, ids.OtherProperty, ownership.Id, ids.Admin, default));
        Assert.Equal(WriteStatus.NotFound, await repository.AddAsAdministratorAsync(new(ids.Community, Guid.NewGuid(), ids.Property,
            ids.ForeignPerson, Start, ids.Admin, Now), ids.Admin, default));
        Assert.Equal(WriteStatus.NotFound, await repository.AddAsAdministratorAsync(new(ids.OtherCommunity, Guid.NewGuid(), ids.Property,
            ids.ForeignPerson, Start, ids.Admin, Now), ids.Admin, default));
        Assert.Equal(WriteStatus.NotFound, await repository.AddAsAdministratorAsync(new(ids.Community, Guid.NewGuid(), ids.Property,
            ids.Person, Start, ids.Member, Now), ids.Member, default));
        Assert.Equal(WriteStatus.NotFound, await repository.EndAsAdministratorAsync(ids.Community, ids.Property, ownership.Id,
            ids.Member, new(Start), Now, default));
        Assert.Equal(WriteStatus.Updated, await repository.EndAsAdministratorAsync(ids.Community, ids.Property, ownership.Id,
            ids.Admin, new(Start), Now.AddMinutes(1), default));
        var ended = await repository.GetAsAdministratorAsync(ids.Community, ids.Property, ownership.Id, ids.Admin, default);
        Assert.Equal(Start, ended!.ValidTo);
        Assert.Equal(ids.Admin, ended.CreatedByUserId);
        Assert.Equal(Now, ended.CreatedAt, TimeSpan.FromMilliseconds(1));
        Assert.Equal(ids.Admin, ended.EndedByUserId);
        Assert.Equal(2, ended.Version);
        Assert.Equal(WriteStatus.Conflict, await repository.EndAsAdministratorAsync(ids.Community, ids.Property, ownership.Id,
            ids.Admin, new(Start.AddDays(1), 2), Now.AddMinutes(2), default));
        // The last civil day is inclusive. Re-registration starts on the next day.
        Assert.Equal(WriteStatus.Conflict, await repository.AddAsAdministratorAsync(new(ids.Community, Guid.NewGuid(), ids.Property,
            ids.Person, Start, ids.Admin, Now), ids.Admin, default));
        Assert.Equal(WriteStatus.Updated, await repository.AddAsAdministratorAsync(new(ids.Community, Guid.NewGuid(), ids.Property,
            ids.Person, Start.AddDays(1), ids.Admin, Now), ids.Admin, default));
        Assert.Equal(3, (await repository.ListAsAdministratorAsync(ids.Community, ids.Property, ids.Admin, new(), default)).Count);
        var firstPage = await repository.ListAsAdministratorAsync(ids.Community, ids.Property, ids.Admin, new(1, 1), default);
        var secondPage = await repository.ListAsAdministratorAsync(ids.Community, ids.Property, ids.Admin, new(2, 1), default);
        Assert.NotEqual(Assert.Single(firstPage).Id, Assert.Single(secondPage).Id);
        Assert.Single(await repository.ListAsAdministratorAsync(ids.Community, ids.Property, ids.Admin, new(Search: "Person B"), default));
        // Persisting an already bounded domain period must preserve its complete audit state.
        var historical = new Ownership(ids.Community, Guid.NewGuid(), ids.Property, ids.Person,
            Start.AddYears(-1), ids.Admin, Now);
        historical.End(Start.AddDays(-1), ids.Admin, Now);
        Assert.Equal(WriteStatus.Updated, await repository.AddAsAdministratorAsync(historical, ids.Admin, default));
        var history = await repository.GetAsAdministratorAsync(ids.Community, ids.Property, historical.Id, ids.Admin, default);
        Assert.Equal(Start.AddDays(-1), history!.ValidTo);
        Assert.Equal(ids.Admin, history.EndedByUserId);
        // Composite foreign keys also protect writes which bypass the repository.
        await using var invalidDb = fixture.Context();
        invalidDb.Ownerships.Add(new(ids.Community, Guid.NewGuid(), ids.Property, ids.ForeignPerson, Start, ids.Admin, Now));
        var invalid = await Assert.ThrowsAsync<DbUpdateException>(() => invalidDb.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ((PostgresException)invalid.InnerException!).SqlState);
    }

    [PostgresFact]
    public async Task ConcurrentDuplicateRegistrationAndClosureProduceOneWinner()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var ids = await SeedAsync(fixture);
        async Task<WriteStatus> RegisterAsync()
        {
            await using var db = fixture.Context();
            return await new OwnershipRepository(db).AddAsAdministratorAsync(new(ids.Community, Guid.NewGuid(), ids.Property,
                ids.Person, Start, ids.Admin, Now), ids.Admin, default);
        }
        var registrations = await Task.WhenAll(RegisterAsync(), RegisterAsync());
        Assert.Single(registrations, item => item == WriteStatus.Updated);
        Assert.Single(registrations, item => item == WriteStatus.Conflict);
        Guid id;
        await using (var read = fixture.Context()) id = (await read.Ownerships.SingleAsync()).Id;
        async Task<WriteStatus> EndAsync()
        {
            await using var db = fixture.Context();
            return await new OwnershipRepository(db).EndAsAdministratorAsync(ids.Community, ids.Property, id,
                ids.Admin, new(Start), Now.AddMinutes(1), default);
        }
        var closures = await Task.WhenAll(EndAsync(), EndAsync());
        Assert.Single(closures, item => item == WriteStatus.Updated);
        Assert.Single(closures, item => item == WriteStatus.Conflict);
        await using var revoked = fixture.Context();
        await revoked.CommunityMemberships.Where(item => item.CommunityId == ids.Community && item.UserId == ids.Admin)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.IsAdministrator, false));
        Assert.Equal(WriteStatus.NotFound, await new OwnershipRepository(revoked).AddAsAdministratorAsync(new(ids.Community,
            Guid.NewGuid(), ids.OtherProperty, ids.Person, Start, ids.Admin, Now), ids.Admin, default));
    }


    [PostgresFact]
    public async Task CorrectionsPreserveOriginalSnapshotsAndRollbackConflicts()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var ids = await SeedAsync(fixture);
        var original = new Ownership(ids.Community, Guid.NewGuid(), ids.Property, ids.Person, Start, ids.Admin, Now);
        await using var db = fixture.Context(); var repository = new OwnershipRepository(db);
        Assert.Equal(WriteStatus.Updated, await repository.AddAsAdministratorAsync(original, ids.Admin, default));
        var replacement = new Ownership(ids.Community, Guid.NewGuid(), ids.Property, ids.OtherPerson, Start.AddDays(1), ids.Admin, Now.AddMinutes(1));
        Assert.Equal(WriteStatus.Updated, await repository.CorrectAsAdministratorAsync(replacement, original.Id, 1, "Wrong person and date", ids.Admin, default));
        var old = await repository.GetAsAdministratorAsync(ids.Community, ids.Property, original.Id, ids.Admin, default);
        Assert.True(old!.IsSuperseded); Assert.Equal(ids.Person, old.PersonId); Assert.Equal(Start, old.ValidFrom);
        Assert.True(Assert.Single(await ((IPersonOwnershipReader)repository).ListAsAdministratorAsync(ids.Community, ids.Person, ids.Admin, new(), default)).IsSuperseded);
        Assert.False(Assert.Single(await ((IPersonOwnershipReader)repository).ListAsAdministratorAsync(ids.Community, ids.OtherPerson, ids.Admin, new(), default)).IsSuperseded);
        Assert.Null(old.ValidTo); Assert.Equal(2, old.Version); Assert.Equal(Now, old.CreatedAt, TimeSpan.FromMilliseconds(1));
        var audit = Assert.Single(await repository.ListCorrectionsAsAdministratorAsync(ids.Community, ids.Property, ids.Admin, new(), default));
        Assert.Equal(original.Id, audit.OriginalOwnershipId); Assert.Equal(replacement.Id, audit.ReplacementOwnershipId);
        Assert.Equal("Wrong person and date", audit.Reason); Assert.Equal(ids.Admin, audit.CorrectedByUserId);
        Assert.Empty(await repository.ListCorrectionsAsAdministratorAsync(ids.OtherCommunity, ids.Property, ids.Admin, new(), default));
        Assert.Empty(await repository.ListCorrectionsAsAdministratorAsync(ids.Community, ids.Property, ids.Member, new(), default));
        Assert.Equal(WriteStatus.Conflict, await repository.EndAsAdministratorAsync(ids.Community, ids.Property, original.Id, ids.Admin, new(Start, 2), Now.AddMinutes(2), default));
        Assert.Equal(WriteStatus.Updated, await repository.EndAsAdministratorAsync(ids.Community, ids.Property, replacement.Id, ids.Admin, new(Start.AddDays(2)), Now.AddMinutes(2), default));
        // Later finalization must not rewrite the correction's snapshot of an open period.
        Assert.Null(Assert.Single(await repository.ListCorrectionsAsAdministratorAsync(ids.Community, ids.Property, ids.Admin, new(), default)).ReplacementValidTo);
        var overlapping = new Ownership(ids.Community, Guid.NewGuid(), ids.Property, ids.Person, Start.AddYears(-1), ids.Admin, Now);
        Assert.Equal(WriteStatus.Updated, await repository.AddAsAdministratorAsync(overlapping, ids.Admin, default));
        var invalid = new Ownership(ids.Community, Guid.NewGuid(), ids.Property, ids.Person, Start, ids.Admin, Now.AddMinutes(3));
        Assert.Equal(WriteStatus.Conflict, await repository.CorrectAsAdministratorAsync(invalid, replacement.Id, 2, "Overlaps another period", ids.Admin, default));
        Assert.False((await repository.GetAsAdministratorAsync(ids.Community, ids.Property, replacement.Id, ids.Admin, default))!.IsSuperseded);
        Assert.Equal(2, (await repository.GetAsAdministratorAsync(ids.Community, ids.Property, replacement.Id, ids.Admin, default))!.Version);
        Assert.Null(await repository.GetAsAdministratorAsync(ids.Community, ids.Property, invalid.Id, ids.Admin, default));
        var foreign = new Ownership(ids.Community, Guid.NewGuid(), ids.Property, ids.ForeignPerson, Start, ids.Admin, Now.AddMinutes(3));
        Assert.Equal(WriteStatus.NotFound, await repository.CorrectAsAdministratorAsync(foreign, replacement.Id, 2, "Foreign person", ids.Admin, default));
        Assert.Equal(WriteStatus.NotFound, await repository.CorrectAsAdministratorAsync(new(ids.Community, Guid.NewGuid(), ids.Property, ids.Person, Start, ids.Member, Now.AddMinutes(3)), replacement.Id, 2, "Member denied", ids.Member, default));
        Assert.Equal(WriteStatus.NotFound, await repository.CorrectAsAdministratorAsync(new(ids.Community, Guid.NewGuid(), ids.OtherProperty,
            ids.Person, Start, ids.Admin, Now.AddMinutes(3)), replacement.Id, 2, "Wrong property", ids.Admin, default));
        Assert.False((await repository.GetAsAdministratorAsync(ids.Community, ids.Property, replacement.Id, ids.Admin, default))!.IsSuperseded);
        Assert.Single(await repository.ListCorrectionsAsAdministratorAsync(ids.Community, ids.Property, ids.Admin, new(), default));
        await Assert.ThrowsAsync<PostgresException>(() => db.GetService<IMigrator>().MigrateAsync("20261205133408_OwnershipHistory"));
        await using var verify = fixture.Context();
        Assert.Single(await verify.OwnershipCorrections.ToListAsync());
    }

    [PostgresFact]
    public async Task ConcurrentCorrectionsProduceOneReplacementAndOneAuditEvent()
    {
        await using var fixture = await ContractDatabase.CreateAsync(); var ids = await SeedAsync(fixture);
        var original = new Ownership(ids.Community, Guid.NewGuid(), ids.Property, ids.Person, Start, ids.Admin, Now);
        await using (var seed = fixture.Context()) await new OwnershipRepository(seed).AddAsAdministratorAsync(original, ids.Admin, default);
        async Task<WriteStatus> CorrectAsync()
        {
            await using var db = fixture.Context();
            return await new OwnershipRepository(db).CorrectAsAdministratorAsync(new(ids.Community, Guid.NewGuid(), ids.Property, ids.OtherPerson,
                Start, ids.Admin, Now.AddMinutes(1)), original.Id, 1, "Correct owner", ids.Admin, default);
        }
        var results = await Task.WhenAll(CorrectAsync(), CorrectAsync());
        Assert.Single(results, item => item == WriteStatus.Updated); Assert.Single(results, item => item == WriteStatus.Conflict);
        await using var read = fixture.Context(); Assert.Equal(2, await read.Ownerships.CountAsync()); Assert.Single(await read.OwnershipCorrections.ToListAsync());
        await AuditAssertions.AssertAppendOnlyAsync(read.OwnershipCorrections);
    }


    [PostgresFact]
    public async Task EndingAndCorrectingTheSameVersionNeverBothSucceed()
    {
        await using var fixture = await ContractDatabase.CreateAsync(); var ids = await SeedAsync(fixture);
        var original = new Ownership(ids.Community, Guid.NewGuid(), ids.Property, ids.Person, Start, ids.Admin, Now);
        await using (var seed = fixture.Context()) await new OwnershipRepository(seed).AddAsAdministratorAsync(original, ids.Admin, default);
        async Task<WriteStatus> CorrectAsync()
        {
            await using var db = fixture.Context();
            return await new OwnershipRepository(db).CorrectAsAdministratorAsync(new(ids.Community, Guid.NewGuid(), ids.Property,
                ids.OtherPerson, Start, ids.Admin, Now.AddMinutes(1)), original.Id, 1, "Correct person", ids.Admin, default);
        }
        async Task<WriteStatus> EndAsync()
        {
            await using var db = fixture.Context();
            return await new OwnershipRepository(db).EndAsAdministratorAsync(ids.Community, ids.Property, original.Id,
                ids.Admin, new(Start), Now.AddMinutes(1), default);
        }
        var results = await Task.WhenAll(CorrectAsync(), EndAsync());
        Assert.Single(results, item => item == WriteStatus.Updated); Assert.Single(results, item => item == WriteStatus.Conflict);
    }

    [PostgresFact]
    public async Task CorrectionMigrationPreservesPreviouslyRegisteredOwnerships()
    {
        await using var fixture = await ContractDatabase.CreateAsync("20261205133408_OwnershipHistory");
        var ids = new SeedIds(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var original = new Ownership(ids.Community, Guid.NewGuid(), ids.Property, ids.Person, Start, ids.Admin, Now);
        await using var db = fixture.Context();
        db.Users.AddRange(new ApplicationUser { Id = ids.Admin }, new ApplicationUser { Id = ids.Member });
        db.Communities.Add(new Community(ids.Community, "Legacy", "UTC"));
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "People" ("CommunityId","Id","Name","Version") VALUES ({ids.Community},{ids.Person},'Legacy admin person',1),({ids.Community},{ids.OtherPerson},'Legacy member person',1);
            INSERT INTO "Properties" ("CommunityId","Id","Name","Kind","Version") VALUES ({ids.Community},{ids.Property},'Legacy property','Residential',1);
            INSERT INTO "CommunityMemberships" ("CommunityId","UserId","IsAdministrator") VALUES ({ids.Community},{ids.Admin},true),({ids.Community},{ids.Member},false);
            INSERT INTO "Ownerships" ("CommunityId","Id","PropertyId","PersonId","ValidFrom","CreatedByUserId","CreatedAt","Version")
            VALUES ({ids.Community},{original.Id},{ids.Property},{ids.Person},{Start},{ids.Admin},{Now},1);
            """);
        await db.GetService<IMigrator>().MigrateAsync("20261208214042_PrepareCommunityPersonLinks");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "CommunityMemberships" SET "PersonId"={ids.Person} WHERE "CommunityId"={ids.Community} AND "UserId"={ids.Admin};
            UPDATE "CommunityMemberships" SET "PersonId"={ids.OtherPerson} WHERE "CommunityId"={ids.Community} AND "UserId"={ids.Member};
            """);
        await db.Database.MigrateAsync(); var repository = new OwnershipRepository(db);
        var preserved = await repository.GetAsAdministratorAsync(ids.Community, ids.Property, original.Id, ids.Admin, default);
        Assert.False(preserved!.IsSuperseded); Assert.Equal(1, preserved.Version);
        Assert.Equal(Start, preserved.ValidFrom); Assert.Null(preserved.ValidTo); Assert.Equal(ids.Person, preserved.PersonId);
        Assert.Equal(ids.Admin, preserved.CreatedByUserId); Assert.Equal(Now, preserved.CreatedAt, TimeSpan.FromMilliseconds(1));
        Assert.Empty(await repository.ListCorrectionsAsAdministratorAsync(ids.Community, ids.Property, ids.Admin, new(), default));
    }

    private sealed record SeedIds(Guid Community, Guid OtherCommunity, Guid Admin, Guid Member, Guid Property,
        Guid OtherProperty, Guid Person, Guid OtherPerson, Guid ForeignPerson);

    private static async Task<SeedIds> SeedAsync(ContractDatabase fixture)
    {
        var ids = new SeedIds(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await using var db = fixture.Context();
        db.Users.AddRange(new ApplicationUser { Id = ids.Admin }, new ApplicationUser { Id = ids.Member });
        db.Communities.AddRange(new Community(ids.Community, "A", "Europe/Madrid"), new Community(ids.OtherCommunity, "B", "Europe/Madrid"));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, ids.Community, ids.Admin, true), MembershipFixtures.Create(db, ids.Community, ids.Member, false));
        db.Properties.AddRange(new Property(ids.Community, ids.Property, "Flat", PropertyKind.Residential),
            new Property(ids.Community, ids.OtherProperty, "Shop", PropertyKind.Commercial));
        db.People.AddRange(new Person(ids.Community, ids.Person, "Person A", null), new Person(ids.Community, ids.OtherPerson, "Person B", null),
            new Person(ids.OtherCommunity, ids.ForeignPerson, "Foreign", null));
        await db.SaveChangesAsync();
        return ids;
    }
}
