using ComunitApp.Application.Common;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Ownerships;
using ComunitApp.Domain.People;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class ArchiveRepositoryTests
{
    [PostgresFact]
    public async Task ArchiveIsScopedGuardedVersionedAndAudited()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var community = Guid.NewGuid(); var other = Guid.NewGuid(); var admin = Guid.NewGuid(); var member = Guid.NewGuid();
        var home = Guid.NewGuid(); var shop = Guid.NewGuid(); var anna = Guid.NewGuid(); var bernat = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        db.Users.AddRange(new ApplicationUser { Id = admin, UserName = "admin" }, new ApplicationUser { Id = member });
        db.Communities.AddRange(new Community(community, "A", "UTC"), new Community(other, "B", "UTC"));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, admin, true), MembershipFixtures.Create(db, community, member));
        db.Properties.AddRange(new Property(community, home, "Home", PropertyKind.Residential), new Property(community, shop, "Shop", PropertyKind.Commercial));
        db.People.AddRange(new Person(community, anna, "Anna", null), new Person(community, bernat, "Bernat", null));
        db.Ownerships.Add(new Ownership(community, Guid.NewGuid(), home, anna, DateOnly.FromDateTime(now.UtcDateTime).AddDays(-1), admin, now));
        await db.SaveChangesAsync();
        var properties = new PropertyRepository(db); var people = new PersonRepository(db);

        Assert.Equal(ArchiveStatus.NotFound, await properties.SetArchivedAsAdministratorAsync(community, shop, member, true, new(1, "Denied"), now, default));
        Assert.Equal(ArchiveStatus.NotFound, await properties.SetArchivedAsAdministratorAsync(other, shop, admin, true, new(1, "Foreign"), now, default));
        Assert.Equal(ArchiveStatus.InUse, await properties.SetArchivedAsAdministratorAsync(community, home, admin, true, new(1, "Owned"), now, default));
        Assert.Equal(ArchiveStatus.InUse, await people.SetArchivedAsAdministratorAsync(community, anna, admin, true, new(1, "Owner"), now, default));

        async Task<ArchiveStatus> Archive()
        {
            await using var connection = fixture.Context();
            return await new PropertyRepository(connection).SetArchivedAsAdministratorAsync(community, shop, admin, true, new(1, "Closed"), now, default);
        }
        var results = await Task.WhenAll(Archive(), Archive());
        Assert.Single(results, result => result == ArchiveStatus.Updated);
        Assert.Single(results, result => result == ArchiveStatus.Conflict);
        Assert.Equal(ArchiveStatus.Conflict, await properties.SetArchivedAsAdministratorAsync(community, shop, admin, true, new(2, "Twice"), now, default));
        Assert.DoesNotContain(await properties.ListAsync(community, default), item => item.Id == shop);
        Assert.True((await properties.ListAsync(community, default, includeArchived: true)).Single(item => item.Id == shop).IsArchived);

        Assert.Equal(ArchiveStatus.Updated, await people.SetArchivedAsAdministratorAsync(community, bernat, admin, true, new(1, "Moved"), now, default));
        Assert.DoesNotContain(await people.ListAsAdministratorAsync(community, admin, new(), default), item => item.Id == bernat);
        var rejected = new Ownership(community, Guid.NewGuid(), home, bernat, DateOnly.FromDateTime(now.UtcDateTime), admin, now);
        Assert.NotEqual(WriteStatus.Updated, await new OwnershipRepository(db).AddAsAdministratorAsync(rejected, admin, default));
        Assert.Equal(1, await db.Ownerships.CountAsync());
        Assert.Equal(ArchiveStatus.Updated, await properties.SetArchivedAsAdministratorAsync(community, shop, admin, false, new(2, "Reopened"), now.AddMinutes(1), default));
        Assert.Equal(ArchiveStatus.Updated, await people.SetArchivedAsAdministratorAsync(community, bernat, admin, false, new(2, "Returned"), now.AddMinutes(1), default));

        var audits = await db.ArchiveAudits.AsNoTracking().OrderBy(item => item.TargetKind).ThenBy(item => item.Version).ToListAsync();
        Assert.Equal(4, audits.Count);
        Assert.All(audits, audit => { Assert.Equal(community, audit.CommunityId); Assert.Equal(admin, audit.ActorUserId); });
        Assert.Equal([ArchiveAudit.Archived, ArchiveAudit.Restored], audits.Where(a => a.TargetId == shop).Select(a => a.Action));
        Assert.Equal("Closed", audits.First(a => a.TargetId == shop).Reason);
    }
}
