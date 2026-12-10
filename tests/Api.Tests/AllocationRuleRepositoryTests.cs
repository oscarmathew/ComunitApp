using ComunitApp.Application.Allocation;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Coefficients;
using Microsoft.AspNetCore.Identity;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;
namespace ComunitApp.Api.Tests;

public sealed class AllocationRuleRepositoryTests
{
    [PostgresFact]
    public async Task RulesAreScopedVersionedAndPreviewExcludesArchivedProperties()
    {
        await using var fixture = await ContractDatabase.CreateAsync(); await using var db = fixture.Context();
        var user = Guid.NewGuid(); var member = Guid.NewGuid(); var community = Guid.NewGuid(); var other = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        db.Users.AddRange(new ApplicationUser { Id = user, UserName = "admin" }, new ApplicationUser { Id = member });
        db.Communities.AddRange(new Community(community, "A", "UTC"), new Community(other, "B", "UTC"));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, user, true), MembershipFixtures.Create(db, other, user, true), MembershipFixtures.Create(db, community, member));
        var first = new Property(community, Guid.NewGuid(), "1A", PropertyKind.Residential); var second = new Property(community, Guid.NewGuid(), "1B", PropertyKind.Commercial);
        var foreign = new Property(other, Guid.NewGuid(), "X", PropertyKind.Residential);
        db.Properties.AddRange(first, second, foreign); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var repository = new AllocationRuleRepository(db); var rule = Guid.NewGuid();
        AllocationRuleRevision Revision(long version, string name, Guid actor, DateTimeOffset at, params Guid[] properties) =>
            new(community, rule, Guid.NewGuid(), version, name, AllocationMethod.Equal, null, properties, "Acord", actor, at);

        Assert.Equal(AllocationWriteStatus.NotFound, await repository.AppendAsAdministratorAsync(Revision(1, "Ascensor", member, now, first.Id), 0, member, default));
        Assert.Equal(AllocationWriteStatus.ReferencesInvalid, await repository.AppendAsAdministratorAsync(Revision(1, "Ascensor", user, now, first.Id, foreign.Id), 0, user, default));
        Assert.Equal(AllocationWriteStatus.Updated, await repository.AppendAsAdministratorAsync(Revision(1, "Ascensor", user, now, first.Id, second.Id), 0, user, default));
        Assert.Null(await repository.GetAsAdministratorAsync(community, rule, member, default));
        Assert.Null(await repository.GetAsAdministratorAsync(other, rule, user, default));
        Assert.Null(await repository.ListAsAdministratorAsync(community, member, new(), default));

        async Task<AllocationWriteStatus> Change(string name)
        {
            await using var connection = fixture.Context();
            return await new AllocationRuleRepository(connection).AppendAsAdministratorAsync(Revision(2, name, user, now.AddSeconds(1), first.Id, second.Id), 1, user, default);
        }
        var results = await Task.WhenAll(Change("Ascensor A"), Change("Ascensor B"));
        Assert.Single(results, result => result == AllocationWriteStatus.Updated); Assert.Single(results, result => result == AllocationWriteStatus.Conflict);
        Assert.Equal(2, (await repository.GetAsAdministratorAsync(community, rule, user, default))!.Version);
        Assert.Equal(2, (await repository.HistoryAsAdministratorAsync(community, rule, user, new(), default)).Count);

        var duplicate = new AllocationRuleRevision(community, Guid.NewGuid(), Guid.NewGuid(), 1, (await repository.GetAsAdministratorAsync(community, rule, user, default))!.Name.ToLowerInvariant(),
            AllocationMethod.Equal, null, [first.Id], "Dup", user, now);
        Assert.Equal(AllocationWriteStatus.NameInUse, await repository.AppendAsAdministratorAsync(duplicate, 0, user, default));

        var archivedAt = now.AddMinutes(5);
        await db.Properties.Where(property => property.CommunityId == community && property.Id == second.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(property => property.IsArchived, true).SetProperty(property => property.Version, 2L));
        db.ArchiveAudits.Add(new ArchiveAudit(community, ArchiveAudit.PropertyTarget, second.Id, 2, ArchiveAudit.Archived, user, archivedAt, "Baixa")); await db.SaveChangesAsync();
        var before = (await repository.PreviewDataAsAdministratorAsync(community, rule, archivedAt.AddSeconds(-1), user, default))!;
        var after = (await repository.PreviewDataAsAdministratorAsync(community, rule, archivedAt, user, default))!;
        Assert.All(before.Participants, participant => Assert.False(participant.Archived));
        Assert.True(after.Participants.Single(participant => participant.PropertyId == second.Id).Archived);
        Assert.Null(await repository.PreviewDataAsAdministratorAsync(community, rule, archivedAt, member, default));

        // A rename preserves the configured archived participant; previews continue to exclude it.
        Assert.Equal(AllocationWriteStatus.Updated, await repository.AppendAsAdministratorAsync(Revision(3, "Renamed", user, archivedAt.AddSeconds(1), first.Id, second.Id), 2, user, default));
        Assert.Equal(2, (await repository.GetAsAdministratorAsync(community, rule, user, default))!.PropertyIds.Count);
        var latestRevision = await db.AllocationRuleRevisions.AsNoTracking().Where(item => item.RuleId == rule).OrderByDescending(item => item.Version).FirstAsync();
        async Task Immutable(Func<Task> write)
        {
            var error = await Assert.ThrowsAsync<PostgresException>(write);
            Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
            Assert.Contains("immutable", error.MessageText);
        }
        await Immutable(async () => { await db.AllocationRuleRevisions.Where(item => item.Id == latestRevision.Id).ExecuteUpdateAsync(set => set.SetProperty(item => item.Reason, "Tampered")); });
        await Immutable(async () => { await db.AllocationRuleParticipants.Where(item => item.RevisionId == latestRevision.Id).ExecuteDeleteAsync(); });
        var third = new Property(community, Guid.NewGuid(), "3A", PropertyKind.Residential);
        db.Properties.Add(third); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        await Immutable(async () => { await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "AllocationRuleParticipants" ("CommunityId", "RevisionId", "PropertyId") VALUES ({community}, {latestRevision.Id}, {third.Id})
            """); });
        var sorted = await repository.ListAsAdministratorAsync(community, user, new(1, 1, "Renamed", "name", true, true), default);
        Assert.Single(sorted!); Assert.Equal("Renamed", sorted![0].Name);

        var previous = (await db.Database.GetAppliedMigrationsAsync()).TakeWhile(id => !id.EndsWith("_AllocationRules")).Last();
        var rollback = await Assert.ThrowsAsync<PostgresException>(() => db.GetService<IMigrator>().MigrateAsync(previous));
        Assert.Contains("history must be preserved", rollback.MessageText);
    }
    [PostgresFact]
    public async Task GlobalAdministratorWithoutMembershipPreviewsCurrentCoefficientModelAndLosesAccessOnRevocation()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var community = Guid.NewGuid(); var user = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        db.Users.Add(new ApplicationUser { Id = user });
        var role = new IdentityRole<Guid>("GlobalAdministrator") { Id = Guid.NewGuid(), NormalizedName = "GLOBALADMINISTRATOR" };
        db.Roles.Add(role); db.UserRoles.Add(new() { UserId = user, RoleId = role.Id });
        db.Communities.Add(new Community(community, "Fictitious coefficients", "UTC"));
        var a = new Property(community, Guid.NewGuid(), "A", PropertyKind.Residential);
        var b = new Property(community, Guid.NewGuid(), "B", PropertyKind.Commercial);
        db.Properties.AddRange(a, b);
        var policy = new CoefficientPolicyRevision(community, Guid.NewGuid(), 1, CoefficientModel.Percentage, "Setup", user, now);
        db.CoefficientPolicyRevisions.Add(policy);
        db.PropertyCoefficientRevisions.AddRange(
            new(community, a.Id, Guid.NewGuid(), policy.Id, 1, 25m, CoefficientModel.Percentage, "Setup", user, now),
            new(community, b.Id, Guid.NewGuid(), policy.Id, 1, 75m, CoefficientModel.Percentage, "Setup", user, now));
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var repository = new AllocationRuleRepository(db); var rule = Guid.NewGuid();
        Assert.Equal(AllocationWriteStatus.Updated, await repository.AppendAsAdministratorAsync(
            new(community, rule, Guid.NewGuid(), 1, "General", AllocationMethod.Coefficient, null, [a.Id, b.Id], "Setup", user, now), 0, user, default));
        var data = (await repository.PreviewDataAsAdministratorAsync(community, rule, now, user, default))!;
        Assert.Equal([25m, 75m], data.Participants.Select(item => item.Coefficient!.Value));
        Assert.Empty(await db.CommunityMemberships.ToListAsync());
        db.CoefficientPolicyRevisions.Add(new(community, Guid.NewGuid(), 2, CoefficientModel.RelativeWeight, "New model", user, now.AddSeconds(1)));
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        data = (await repository.PreviewDataAsAdministratorAsync(community, rule, now, user, default))!;
        Assert.All(data.Participants, item => Assert.Null(item.Coefficient));
        await db.UserRoles.Where(item => item.UserId == user).ExecuteDeleteAsync();
        Assert.Null(await repository.GetAsAdministratorAsync(community, rule, user, default));
        Assert.Equal(AllocationWriteStatus.NotFound, await repository.AppendAsAdministratorAsync(
            new(community, rule, Guid.NewGuid(), 2, "Denied", AllocationMethod.Equal, null, [a.Id], "Revoked", user, now), 1, user, default));
    }

}
