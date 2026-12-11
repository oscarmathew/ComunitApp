using ComunitApp.Application.Budgets;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class BudgetRepositoryTests
{
    [PostgresFact]
    public async Task AnnualBudgetPreservesAgreementsAcrossRevisionsAndConcurrentEdits()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var admin = Guid.NewGuid();
        var member = Guid.NewGuid();
        var community = Guid.NewGuid();
        var other = Guid.NewGuid();
        var category = Guid.NewGuid();
        var foreign = Guid.NewGuid();
        db.Users.AddRange(new ApplicationUser { Id = admin }, new ApplicationUser { Id = member });
        db.Communities.AddRange(new Community(community, "A", "UTC"), new Community(other, "B", "UTC"));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, admin, true), MembershipFixtures.Create(db, community, member));
        db.ExpenseCategories.AddRange(new ExpenseCategory(community, category, "Aigua", null), new ExpenseCategory(other, foreign, "Gas", null));
        await db.SaveChangesAsync();

        var repo = new BudgetRepository(db);
        DateOnly start = new(2027, 4, 1);
        DraftBudget draft = new(new(2028, 3, 31), 0, "5.125", [new(category, "12.34")]);
        Assert.Equal(Failure.NotFound, (await repo.SaveAsync(community, start, draft, member, default)).Error);
        Assert.Equal(Failure.Invalid, (await repo.SaveAsync(community, start, draft with { Lines = [new(foreign, "1")] }, admin, default)).Error);
        Assert.Empty(await repo.ListAsync(community, admin, default));
        Assert.Equal(1, (await repo.SaveAsync(community, start, draft, admin, default)).Value);
        Assert.Equal(Failure.Conflict, (await repo.SaveAsync(community, start.AddDays(1), draft with { End = draft.End.AddDays(1) }, admin, default)).Error);
        var approval = new ApproveBudget(1, start, start, "Acta 1", null);
        Assert.Equal(2, (await repo.ApproveAsync(community, start, approval, admin, default)).Value);
        Assert.Equal(Failure.Conflict, (await repo.ApproveAsync(community, start, approval, admin, default)).Error);
        async Task<Outcome<int>> Revise()
        {
            await using var connection = fixture.Context();
            return await new BudgetRepository(connection).SaveAsync(community, start,
                draft with { ExpectedVersion = 2, Lines = [new(category, "0.00")], ReserveRate = null }, admin, default);
        }
        var concurrent = await Task.WhenAll(Revise(), Revise());
        Assert.Single(concurrent, outcome => outcome.Value == 3);
        Assert.Single(concurrent, outcome => outcome.Error == Failure.Conflict);
        Assert.Equal(Failure.Invalid, (await repo.ApproveAsync(community, start, approval with { ExpectedVersion = 3 }, admin, default)).Error);
        Assert.Equal(4, (await repo.ApproveAsync(community, start, approval with { ExpectedVersion = 3, Agreement = "Acta 2", Reason = "Estalvi" }, admin, default)).Value);
        var original = Assert.IsType<BudgetDetails>(await repo.ReadAsync(community, start, 2, admin, default));
        Assert.Equal("12.34", Assert.Single(original.Lines).Amount);
        Assert.Equal("Acta 1", original.Entry.Agreement);
        Assert.Equal("5.125000", original.Entry.ReserveRate);
        var latest = Assert.IsType<BudgetDetails>(await repo.ReadAsync(community, start, 4, admin, default));
        Assert.Equal("0.00", Assert.Single(latest.Lines).Amount);
        Assert.Null(latest.Entry.ReserveRate);
        Assert.Null(await repo.ReadAsync(community, start, 4, member, default));
        Assert.Empty(await repo.ListAsync(other, admin, default));
        Assert.Equal(4, (await repo.ListAsync(community, admin, default)).Count);
        var mutation = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM budget_lines WHERE community={community} AND version=2"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, mutation.SqlState);
    }
}
