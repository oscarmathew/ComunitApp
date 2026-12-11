using ComunitApp.Application.Allocation;
using ComunitApp.Application.Budgets;
using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Dues;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Finance;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class DuesPreviewTests
{
    private sealed class SignedIn(Guid id) : ICurrentAccount
    {
        public Guid? UserId => id;
        public bool IsAuthenticated => true;
        public Task<Account?> GetAsync(CancellationToken ct) => Task.FromResult<Account?>(new(id, false));
    }

    [PostgresFact]
    public async Task MonthlyPreviewUsesApprovedRatesCategoryRulesAndCommunityAccounts()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var community = Guid.NewGuid();
        var other = Guid.NewGuid();
        var admin = Guid.NewGuid();
        var member = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var home = new Property(community, Guid.NewGuid(), "1-1", PropertyKind.Residential);
        var shop = new Property(community, Guid.NewGuid(), "Local", PropertyKind.Commercial);
        var light = new ExpenseCategory(community, Guid.NewGuid(), "Llum", null);
        var heat = new ExpenseCategory(community, Guid.NewGuid(), "Calefacció", null);
        var mainAccount = new BankAccount(community, Guid.NewGuid(), "Cobrament", admin, now);
        var reserveAccount = new BankAccount(community, Guid.NewGuid(), "Reserva", admin, now);
        var foreignAccount = new BankAccount(other, Guid.NewGuid(), "Extern", admin, now);
        db.Users.AddRange(new ApplicationUser { Id = admin }, new ApplicationUser { Id = member });
        db.Communities.AddRange(new Community(community, "A", "UTC"), new Community(other, "B", "UTC"));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, admin, true),
            MembershipFixtures.Create(db, community, member));
        db.Properties.AddRange(home, shop);
        db.ExpenseCategories.AddRange(light, heat);
        db.BankAccounts.AddRange(mainAccount, reserveAccount, foreignAccount);
        await db.SaveChangesAsync();

        var rules = new AllocationRuleRepository(db);
        var common = Guid.NewGuid();
        var heating = Guid.NewGuid();
        Assert.Equal(AllocationWriteStatus.Updated, await rules.AppendAsAdministratorAsync(
            new(community, common, Guid.NewGuid(), 1, "Totes", AllocationMethod.Equal, null, [home.Id, shop.Id], "Acord", admin, now),
            0, admin, default));
        Assert.Equal(AllocationWriteStatus.Updated, await rules.AppendAsAdministratorAsync(
            new(community, heating, Guid.NewGuid(), 1, "Habitatges", AllocationMethod.Equal, heat.Id, [home.Id], "Acord", admin, now),
            0, admin, default));
        var budgets = new BudgetRepository(db);
        DateOnly start = new(2027, 1, 1);
        var draft = new DraftBudget(new(2027, 12, 31), 0, "10", [new(light.Id, "1200"), new(heat.Id, "1200")]);
        await budgets.SaveAsync(community, start, draft, admin, default);
        await budgets.ApproveAsync(community, start, new(1, start, start, "Acta 1", null), admin, default);

        DuesPreviewService Service(Guid user)
        {
            var account = new SignedIn(user);
            return new(account, new BudgetService(account, new CommunityAccessPolicy(new CommunityRepository(db), account), budgets),
                new AllocationRuleService(rules, account, TimeProvider.System), new BankAccountRepository(db), TimeProvider.System);
        }
        var input = new DuesPreviewInput(start, 2, new(2027, 2, 5), mainAccount.Id, reserveAccount.Id,
            [new(light.Id, common), new(heat.Id, heating)]);
        var service = Service(admin);
        var preview = Assert.IsType<DuesPreview>((await service.PreviewAsync(community, input, default)).Value);
        Assert.Equal(new DueAmounts("200.00", "20.00", "220.00", "9.09"), preview.Totals);
        Assert.Equal("165.00", preview.Properties.Single(row => row.PropertyId == home.Id).Amounts.Total);
        Assert.Equal("55.00", preview.Properties.Single(row => row.PropertyId == shop.Id).Amounts.Total);
        Assert.Equal(reserveAccount.Id, preview.ReserveAccount!.Id);
        Assert.Equal(Failure.NotFound, (await Service(member).PreviewAsync(community, input, default)).Error);
        Assert.Equal(Failure.Invalid, (await service.PreviewAsync(community, input with { ReserveAccountId = mainAccount.Id }, default)).Error);
        Assert.Equal(Failure.Invalid, (await service.PreviewAsync(community, input with { ReserveAccountId = foreignAccount.Id }, default)).Error);
        Assert.Equal(Failure.Invalid, (await service.PreviewAsync(community, input with { Rules = [new(light.Id, heating), new(heat.Id, common)] }, default)).Error);

        var repository = new DuesSettingsRepository(db);
        DuesSettingsService Settings(Guid user)
        {
            var account = new SignedIn(user);
            return new(account, new BudgetService(account, new CommunityAccessPolicy(new CommunityRepository(db), account), budgets),
                Service(user), repository);
        }
        var settings = Settings(admin);
        Assert.Equal(0, (await settings.ReadAsync(community, start, 2, default)).Value!.Revision);
        Assert.Equal(Failure.NotFound, (await Settings(member).SaveAsync(community, new(0, input), default)).Error);
        Assert.Equal(Failure.NotFound, (await repository.AppendAsync(community, new(0, input), member, default)).Error);
        Assert.Equal(Failure.Invalid, (await settings.SaveAsync(community, new(0, input with { ReserveAccountId = foreignAccount.Id }), default)).Error);
        Assert.Equal(1, (await settings.SaveAsync(community, new(0, input), default)).Value);
        Assert.Equal(Failure.NotFound, (await Settings(member).ReadAsync(community, start, 2, default)).Error);
        Assert.Equal(0, (await repository.ReadAsync(other, start, 2, admin, default)).Revision);
        var saved = (await settings.ReadAsync(community, start, 2, default)).Value!;
        Assert.Equal(mainAccount.Id, saved.CollectionAccountId);
        Assert.Equal(reserveAccount.Id, saved.ReserveAccountId);
        Assert.True(saved.Rules.ToHashSet().SetEquals(input.Rules));
        Assert.Equal(1, (await settings.SaveAsync(community, new(1, input with { DueDate = start }), default)).Value);
        var changed = input with { Rules = [new(light.Id, common), new(heat.Id, common)] };
        Assert.Equal(2, (await settings.SaveAsync(community, new(1, changed), default)).Value);
        Assert.Equal(Failure.Conflict, (await settings.SaveAsync(community, new(1, input), default)).Error);
        Assert.All((await settings.ReadAsync(community, start, 2, default)).Value!.Rules, row => Assert.Equal(common, row.RuleId));

        var effective = new DateOnly(2027, 3, 1);
        await budgets.SaveAsync(community, start, draft with { ExpectedVersion = 2, ReserveRate = null }, admin, default);
        await budgets.ApproveAsync(community, start, new(3, effective, effective, "Acta 2", "Revisió"), admin, default);
        Assert.Equal(Failure.Invalid, (await service.PreviewAsync(community, input with { DueDate = effective }, default)).Error);
        var updated = (await service.PreviewAsync(community, input with
            { BudgetVersion = 4, DueDate = effective, ReserveAccountId = null }, default)).Value!;
        Assert.Null(updated.ReserveAccount);
        Assert.Equal(0, (await settings.ReadAsync(community, start, 4, default)).Value!.Revision);
        var revised = input with { BudgetVersion = 4, DueDate = effective };
        Assert.Equal(Failure.Invalid, (await settings.SaveAsync(community, new(0, revised), default)).Error);
        Assert.Equal(1, (await settings.SaveAsync(community, new(0, revised with { ReserveAccountId = null }), default)).Value);
        Assert.Equal(2, (await settings.ReadAsync(community, start, 2, default)).Value!.Revision);
        Assert.Equal(new DueAmounts("200.00", "0.00", "200.00", "0.00"), updated.Totals);
    }
}
