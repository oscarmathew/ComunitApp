using ComunitApp.Application.Common;
using ComunitApp.Application.Ownerships;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Ownerships;
using ComunitApp.Domain.People;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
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

    private sealed record SeedIds(Guid Community, Guid OtherCommunity, Guid Admin, Guid Member, Guid Property,
        Guid OtherProperty, Guid Person, Guid OtherPerson, Guid ForeignPerson);

    private static async Task<SeedIds> SeedAsync(ContractDatabase fixture)
    {
        var ids = new SeedIds(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await using var db = fixture.Context();
        db.Users.AddRange(new ApplicationUser { Id = ids.Admin }, new ApplicationUser { Id = ids.Member });
        db.Communities.AddRange(new Community(ids.Community, "A", "Europe/Madrid"), new Community(ids.OtherCommunity, "B", "Europe/Madrid"));
        db.CommunityMemberships.AddRange(new CommunityMembership(ids.Community, ids.Admin, true), new CommunityMembership(ids.Community, ids.Member, false));
        db.Properties.AddRange(new Property(ids.Community, ids.Property, "Flat", PropertyKind.Residential),
            new Property(ids.Community, ids.OtherProperty, "Shop", PropertyKind.Commercial));
        db.People.AddRange(new Person(ids.Community, ids.Person, "Person A", null), new Person(ids.Community, ids.OtherPerson, "Person B", null),
            new Person(ids.OtherCommunity, ids.ForeignPerson, "Foreign", null));
        await db.SaveChangesAsync();
        return ids;
    }
}
