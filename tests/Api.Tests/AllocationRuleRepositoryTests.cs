using ComunitApp.Application.Allocation;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Communities;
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

        var previous = (await db.Database.GetAppliedMigrationsAsync()).TakeWhile(id => !id.EndsWith("_AllocationRules")).Last();
        var rollback = await Assert.ThrowsAsync<PostgresException>(() => db.GetService<IMigrator>().MigrateAsync(previous));
        Assert.Contains("history must be preserved", rollback.MessageText);
    }
}
