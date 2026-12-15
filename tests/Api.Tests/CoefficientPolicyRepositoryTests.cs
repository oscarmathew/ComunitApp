using ComunitApp.Application.Common;
using ComunitApp.Domain.Coefficients;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class CoefficientPolicyRepositoryTests
{
    [PostgresFact]
    public async Task PoliciesAreCommunityScopedAppendOnlyAndConflictUnderConcurrentChanges()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var user = Guid.NewGuid(); var member = Guid.NewGuid(); var community = Guid.NewGuid(); var other = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using var db = fixture.Context();
        db.Users.AddRange(new ApplicationUser { Id = user, UserName = "admin" }, new ApplicationUser { Id = member });
        db.Communities.AddRange(new Community(community, "A", "Europe/Madrid"), new Community(other, "B", "Europe/Madrid"));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, user, true), MembershipFixtures.Create(db, other, user, true), MembershipFixtures.Create(db, community, member, false));
        await db.SaveChangesAsync(); var repository = new CoefficientPolicyRepository(db);
        var initial = await repository.GetAsAdministratorAsync(community, user, default);
        Assert.Equal("Percentage", initial!.Model); Assert.Equal(0, initial.Version); Assert.Null(initial.EffectiveFrom);
        Assert.Null(await repository.GetAsAdministratorAsync(community, member, default));
        Assert.Null(await repository.GetAsAdministratorAsync(Guid.NewGuid(), user, default));
        Assert.Equal(WriteStatus.NotFound, await repository.AppendAsAdministratorAsync(new(community, Guid.NewGuid(), 1, CoefficientModel.RelativeWeight, "Denied", member, now), 0, member, default));
        Assert.Equal(WriteStatus.Updated, await repository.AppendAsAdministratorAsync(new(community, Guid.NewGuid(), 1, CoefficientModel.Percentage, "Initial", user, now), 0, user, default));
        async Task<WriteStatus> ChangeAsync()
        {
            await using var connection = fixture.Context();
            return await new CoefficientPolicyRepository(connection).AppendAsAdministratorAsync(new(community, Guid.NewGuid(), 2,
                CoefficientModel.RelativeWeight, "Change", user, now.AddMinutes(1)), 1, user, default);
        }
        var results = await Task.WhenAll(ChangeAsync(), ChangeAsync());
        Assert.Single(results, item => item == WriteStatus.Updated); Assert.Single(results, item => item == WriteStatus.Conflict);
        var history = await repository.HistoryAsAdministratorAsync(community, user, new(), default);
        Assert.Equal(2, history.Count); Assert.Equal(2, history[0].Version); Assert.Equal("Percentage", history[1].Model);
        Assert.Equal("Initial", history[1].Reason); Assert.Equal(user, history[1].ChangedByUserId);
        Assert.Equal("RelativeWeight", (await repository.GetAsAdministratorAsync(community, user, default))!.Model);
        Assert.Equal("Percentage", (await repository.GetAsAdministratorAsync(other, user, default))!.Model);
        Assert.Empty(await repository.HistoryAsAdministratorAsync(other, user, new(), default));
        Assert.Empty(await repository.HistoryAsAdministratorAsync(community, member, new(), default));
        Assert.Single(await repository.HistoryAsAdministratorAsync(community, user, new(1, 1), default));
        Assert.Single(await repository.HistoryAsAdministratorAsync(community, user, new(2, 1), default));
        Assert.Equal(WriteStatus.Conflict, await repository.AppendAsAdministratorAsync(new(community, Guid.NewGuid(), 3,
            CoefficientModel.Percentage, "Clock went backwards", user, now), 2, user, default));
        await db.CommunityMemberships.Where(item => item.CommunityId == community && item.UserId == user)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.IsAdministrator, false));
        Assert.Equal(WriteStatus.NotFound, await repository.AppendAsAdministratorAsync(new(community, Guid.NewGuid(), 3,
            CoefficientModel.Percentage, "Revoked", user, now.AddMinutes(2)), 2, user, default));
        Assert.Equal(2, await db.CoefficientPolicyRevisions.CountAsync());
        await AuditAssertions.AssertAppendOnlyAsync(db.CoefficientPolicyRevisions);
        var previousMigration = (await db.Database.GetAppliedMigrationsAsync()).TakeWhile(id => !id.EndsWith("_CoefficientPolicy")).Last();
        var rollback = await Assert.ThrowsAsync<PostgresException>(() => db.GetService<IMigrator>().MigrateAsync(previousMigration));
        Assert.Contains("history must be preserved", rollback.MessageText);
        Assert.Equal(2, await db.CoefficientPolicyRevisions.CountAsync());
    }
}
