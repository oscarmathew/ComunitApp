using ComunitApp.Application.People;
using ComunitApp.Application.Properties;
using ComunitApp.Application.Finance;
using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.People;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Finance;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;
namespace ComunitApp.Api.Tests;

public sealed class CommunityUserRepositoryTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
    [PostgresFact]
    public async Task OptionalAccessIsScopedDisablingIsImmediateAndPreservesPersonAndAccount()
    {
        await using var fixture = await ContractDatabase.CreateAsync(); await using var db = fixture.Context();
        var community = Guid.NewGuid(); var other = Guid.NewGuid(); var admin = Guid.NewGuid(); var target = Guid.NewGuid(); var member = Guid.NewGuid(); var category = Guid.NewGuid();
        db.Users.AddRange(new ApplicationUser { Id = admin }, new ApplicationUser { Id = target }, new ApplicationUser { Id = member });
        db.Communities.AddRange(new Community(community, "A", "UTC"), new Community(other, "B", "UTC"));
        var a = MembershipFixtures.Create(db, community, admin, true); var b = MembershipFixtures.Create(db, community, target); var m = MembershipFixtures.Create(db, community, member); var foreign = MembershipFixtures.Create(db, other, target, true);
        db.CommunityMemberships.AddRange(a, b, m, foreign);
        var offline = new Person(community, Guid.NewGuid(), "Offline person without account", null); db.People.Add(offline);
        db.ExpenseCategories.Add(new ExpenseCategory(community, category, "Test", null)); await db.SaveChangesAsync(); var repository = new CommunityUserRepository(db);
        var offlineRow = await repository.GetAsync(community, offline.Id, admin, default); Assert.Null(offlineRow!.UserId);
        Assert.Null(await repository.GetAsync(other, offline.Id, admin, default)); Assert.Empty(await repository.ListAsync(community, member, new(), default));
        Assert.Equal(WriteStatus.Conflict, await repository.ChangeAsync(community, a.PersonId, admin, new(1, false, null, "Self removal"), At, default));
        Assert.Equal(WriteStatus.Updated, await repository.ChangeAsync(community, b.PersonId, admin, new(1, false, null, "Disable locally"), At, default));
        Assert.Equal(1, await db.CommunityAccessAudits.CountAsync()); Assert.Equal(4, await db.CommunityMemberships.IgnoreQueryFilters().CountAsync());
        await AuditAssertions.AssertAppendOnlyAsync(db.CommunityAccessAudits);
        Assert.Equal(0, await db.CommunityMemberships.CountAsync(x => x.CommunityId == community && x.UserId == target));
        Assert.True(await db.CommunityMemberships.AnyAsync(x => x.CommunityId == other && x.UserId == target));
        Assert.Equal(5, await db.People.CountAsync()); Assert.Equal(3, await db.Users.CountAsync());
        Assert.Null(await repository.GetAsync(community, b.PersonId, target, default));
        Assert.Equal(PersonWriteStatus.NotFound, await new PersonRepository(db).AddAsAdministratorAsync(new(community, Guid.NewGuid(), "Denied", null), target, default));
        Assert.Equal(PropertyWriteStatus.NotFound, await new PropertyRepository(db).AddAsAdministratorAsync(new(community, Guid.NewGuid(), "Denied", PropertyKind.Residential), target, default));
        Assert.Equal(FinancialWriteStatus.NotFound, (await new ExpenseRepository(db).CreateAsync(new(community, Guid.NewGuid(), category, new(2026, 12, 8), "Denied", "1.00", target, At, "Manual"), default)).Status);
        Assert.Null(await new ExpenseReportReader(db).ReadAsync(community, target, new(), default));
        Assert.Equal(WriteStatus.Conflict, await repository.ChangeAsync(community, b.PersonId, admin, new(1, true, null, "Stale"), At, default));
        await db.Database.ExecuteSqlRawAsync("CREATE FUNCTION reject_access_audit() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'test audit failure'; END; $$; CREATE TRIGGER reject_access_audit BEFORE INSERT ON \"CommunityAccessAudits\" FOR EACH ROW EXECUTE FUNCTION reject_access_audit();");
        await Assert.ThrowsAsync<DbUpdateException>(() => repository.ChangeAsync(community, b.PersonId, admin, new(2, true, null, "Rollback"), At, default));
        await using (var verify = fixture.Context()) Assert.False((await verify.CommunityMemberships.IgnoreQueryFilters().SingleAsync(x => x.UserId == target && x.CommunityId == community)).IsEnabled);
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_access_audit ON \"CommunityAccessAudits\"; DROP FUNCTION reject_access_audit();"); db.ChangeTracker.Clear();
        Assert.Equal(WriteStatus.Updated, await repository.ChangeAsync(community, b.PersonId, admin, new(2, true, null, "Enable locally"), At, default));
        Assert.False((await repository.GetAsync(community, b.PersonId, admin, default))!.IsAdministrator);
        Assert.Equal(2, (await repository.HistoryAsync(community, b.PersonId, admin, new(), default)).Count);
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"People\" WHERE \"CommunityId\"={community} AND \"Id\"={b.PersonId}"));
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"CommunityMemberships\" (\"CommunityId\",\"UserId\",\"PersonId\",\"IsAdministrator\") VALUES ({other},{admin},{a.PersonId},false)"));
        var extra = Guid.NewGuid(); db.Users.Add(new ApplicationUser { Id = extra }); await db.SaveChangesAsync();
        var duplicate = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"CommunityMemberships\" (\"CommunityId\",\"UserId\",\"PersonId\",\"IsAdministrator\") VALUES ({community},{extra},{b.PersonId},false)"));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
    }
    [PostgresFact]
    public async Task LocalAdministratorsCannotDisableOtherAdministrators()
    {
        await using var fixture = await ContractDatabase.CreateAsync(); var community = Guid.NewGuid(); var first = Guid.NewGuid(); var second = Guid.NewGuid(); Guid p1, p2;
        await using (var db = fixture.Context())
        {
            db.Users.AddRange(new ApplicationUser { Id = first }, new ApplicationUser { Id = second }); db.Communities.Add(new Community(community, "A", "UTC"));
            var a = MembershipFixtures.Create(db, community, first, true); var b = MembershipFixtures.Create(db, community, second, true); p1 = a.PersonId; p2 = b.PersonId; db.CommunityMemberships.AddRange(a, b); await db.SaveChangesAsync();
        }
        async Task<WriteStatus> Disable(Guid actor, Guid person) { await using var db = fixture.Context(); return await new CommunityUserRepository(db).ChangeAsync(community, person, actor, new(1, false, null, "Concurrent"), At, default); }
        var results = await Task.WhenAll(Disable(first, p2), Disable(second, p1)); Assert.All(results, x => Assert.Equal(WriteStatus.Conflict, x));
        await using var verify = fixture.Context(); Assert.Equal(2, await verify.CommunityMemberships.CountAsync(x => x.IsAdministrator));
    }
    [PostgresFact]
    public async Task UpgradeRequiresExplicitLinksAndRevokesUnboundLegacyInvitations()
    {
        await using var fixture = await ContractDatabase.CreateAsync("20261208214042_PrepareCommunityPersonLinks"); await using var db = fixture.Context();
        var community = Guid.NewGuid(); var user = Guid.NewGuid(); var person = Guid.NewGuid(); var invitation = Guid.NewGuid();
        db.Users.Add(new ApplicationUser { Id = user }); db.Communities.Add(new Community(community, "Legacy", "UTC")); await db.SaveChangesAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"People\" (\"CommunityId\",\"Id\",\"Name\",\"Version\") VALUES ({community},{person},'Explicitly selected person',1)");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "CommunityMemberships" ("CommunityId","UserId","IsAdministrator") VALUES ({community},{user},true);
            INSERT INTO "CommunityInvitations" ("Id","CommunityId","IssuedByUserId","Email","TokenHash","ExpiresAt") VALUES ({invitation},{community},{user},'legacy@example.test',{new string('A', 64)},{At.AddYears(1)});
            """);
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.MigrateAsync());
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE \"CommunityMemberships\" SET \"PersonId\"={person} WHERE \"CommunityId\"={community} AND \"UserId\"={user}");
        await db.Database.MigrateAsync(); var membership = await db.CommunityMemberships.SingleAsync(); Assert.Equal(person, membership.PersonId);
        Assert.Single(await db.People.ToListAsync()); Assert.Equal("LegacyLinked", (await db.CommunityAccessAudits.SingleAsync()).Action);
        Assert.NotNull((await db.CommunityInvitations.SingleAsync()).RevokedAt);
        Assert.Null(await new InvitationRepository(db).FindEligibleAsync(new string('A', 64), At, default));
        await Assert.ThrowsAsync<PostgresException>(() => db.GetService<IMigrator>().MigrateAsync("20261208214042_PrepareCommunityPersonLinks"));
    }
}
