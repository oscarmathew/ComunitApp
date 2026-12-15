using ComunitApp.Application.Banking;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Finance;
using ComunitApp.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class StatementProfileRepositoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
    [PostgresFact]
    public async Task ProfilesAreImmutableAccountScopedAuditedAndIdempotentWithBoundedLookups()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var community = Guid.NewGuid(); var other = Guid.NewGuid(); var admin = Guid.NewGuid(); var member = Guid.NewGuid();
        var account = Guid.NewGuid(); var second = Guid.NewGuid(); var foreign = Guid.NewGuid();
        db.Users.AddRange(new ApplicationUser { Id = admin }, new ApplicationUser { Id = member });
        db.Communities.AddRange(new Community(community, "A", "UTC"), new Community(other, "B", "UTC"));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, admin, true), MembershipFixtures.Create(db, other, admin, true), MembershipFixtures.Create(db, community, member));
        db.BankAccounts.AddRange(new BankAccount(community, account, "A", admin, Now), new BankAccount(community, second, "B", admin, Now), new BankAccount(other, foreign, "C", admin, Now));
        await db.SaveChangesAsync();
        var repository = new StatementProfileRepository(db);
        var mapping = new StatementMapping(';', "dd/MM/yyyy", ',', 0, 1, null, 2, 3, 4, 5, false, false, 6);
        var profile = new StatementImportProfile(community, account, Guid.NewGuid(), " Monthly ", mapping.ToLayout(), admin, Now);
        Assert.Equal(FinancialWriteStatus.Written, (await repository.CreateAsync(profile, default)).Status);
        var repeated = await repository.CreateAsync(profile, default);
        Assert.Equal(FinancialWriteStatus.Existing, repeated.Status);
        Assert.Equal(Now, repeated.Value!.CreatedAt); Assert.Equal(admin, repeated.Value.CreatedByUserId);
        Assert.Equal(mapping, repeated.Value.Mapping);
        Assert.Equal(FinancialWriteStatus.Conflict, (await repository.CreateAsync(new(community, account, profile.Id, "Changed", mapping.ToLayout(), admin, Now), default)).Status);
        Assert.Equal(FinancialWriteStatus.Conflict, (await repository.CreateAsync(new(community, second, profile.Id, "Monthly", mapping.ToLayout(), admin, Now), default)).Status);
        Assert.Equal(FinancialWriteStatus.DuplicateName, (await repository.CreateAsync(new(community, account, Guid.NewGuid(), " monthly ", mapping.ToLayout(), admin, Now), default)).Status);
        Assert.Equal(FinancialWriteStatus.Written, (await repository.CreateAsync(new(community, second, Guid.NewGuid(), "Monthly", mapping.ToLayout(), admin, Now), default)).Status);
        Assert.Equal(FinancialWriteStatus.NotFound, (await repository.CreateAsync(new(community, foreign, Guid.NewGuid(), "Foreign account", mapping.ToLayout(), admin, Now), default)).Status);
        Assert.Equal(FinancialWriteStatus.NotFound, (await repository.CreateAsync(new(community, account, Guid.NewGuid(), "Denied", mapping.ToLayout(), member, Now), default)).Status);
        var loaded = await repository.GetAsync(community, account, profile.Id, admin, default);
        Assert.Equal(mapping, loaded!.Mapping); Assert.Equal("Monthly", loaded.Name);
        Assert.Null(await repository.GetAsync(community, second, profile.Id, admin, default));
        Assert.Null(await repository.GetAsync(other, foreign, profile.Id, admin, default));
        Assert.Null(await repository.GetAsync(community, account, profile.Id, member, default));
        Assert.Empty(await repository.ListAsync(community, account, member, new(), default));
        Assert.Equal(profile.Id, Assert.Single(await repository.ListAsync(community, account, admin, new(Search: "Month"), default)).Id);
        Assert.Empty(await repository.ListAsync(community, account, admin, new(Search: "absent"), default));
        Assert.Empty(await repository.ListAsync(community, account, admin, new(Page: 2, PageSize: 1), default));
        Assert.Equal(0, await db.Expenses.CountAsync()); Assert.Equal(0, await db.StatementBatches.CountAsync());
        await AuditAssertions.AssertAppendOnlyAsync(db.StatementImportProfiles);
        var concurrent = new StatementImportProfile(community, account, Guid.NewGuid(), "Concurrent", mapping.ToLayout(), admin, Now);
        async Task<FinancialWrite<StatementProfileDetails>> CreateConcurrently()
        {
            await using var context = fixture.Context();
            return await new StatementProfileRepository(context).CreateAsync(concurrent, default);
        }
        var writes = await Task.WhenAll(CreateConcurrently(), CreateConcurrently());
        Assert.Single(writes, write => write.Status == FinancialWriteStatus.Written);
        Assert.Single(writes, write => write.Status == FinancialWriteStatus.Existing);
        await Assert.ThrowsAsync<PostgresException>(() => db.GetService<IMigrator>().MigrateAsync("20261208094415_IndexStatementSimilarity"));
        await db.GetService<IMigrator>().MigrateAsync();
        Assert.Equal(3, await db.StatementImportProfiles.CountAsync());
        // Authorization must also hold for a retry after the caller loses administration.
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE \"CommunityMemberships\" SET \"IsAdministrator\"=false WHERE \"CommunityId\"={community} AND \"UserId\"={admin}");
        Assert.Equal(FinancialWriteStatus.NotFound, (await repository.CreateAsync(profile, default)).Status);
    }
}
