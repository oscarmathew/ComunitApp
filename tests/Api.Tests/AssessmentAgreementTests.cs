using ComunitApp.Application.Allocation;
using ComunitApp.Application.Assessments;
using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure.Identity;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class AssessmentAgreementTests
{
    private sealed class SignedIn(Guid id) : ICurrentAccount
    {
        public Guid? UserId => id;
        public bool IsAuthenticated => true;
        public Task<Account?> GetAsync(CancellationToken ct) => Task.FromResult<Account?>(new(id, false));
    }

    [PostgresFact]
    public async Task AgreementFreezesReviewedAmountsAndRejectsChangedRulesAndForeignAccess()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        await using var db = fixture.Context();
        var admin = Guid.NewGuid(); var member = Guid.NewGuid(); var community = Guid.NewGuid();
        var other = Guid.NewGuid(); var rule = Guid.NewGuid(); var property = Guid.NewGuid();
        db.Users.AddRange(new ApplicationUser { Id = admin }, new ApplicationUser { Id = member });
        db.Communities.AddRange(new Community(community, "A", "UTC"), new Community(other, "B", "UTC"));
        db.Properties.Add(new Property(community, property, "1-1", PropertyKind.Residential));
        db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, admin, true), MembershipFixtures.Create(db, community, member));
        await db.SaveChangesAsync();
        var rules = new AllocationRuleRepository(db);
        Task<AllocationWriteStatus> Revise(int version, string name) => rules.AppendAsAdministratorAsync(
            new(community, rule, Guid.NewGuid(), version, name, AllocationMethod.Equal, null, [property], "Acord", admin, DateTimeOffset.UtcNow),
            version - 1, admin, default);
        Assert.Equal(AllocationWriteStatus.Updated, await Revise(1, "Escala"));
        var repo = new AssessmentAgreementRepository(db);
        var account = new SignedIn(admin);
        var preview = new AssessmentPreviewService(new AllocationRuleService(rules, account, TimeProvider.System));
        AssessmentAgreementService Service(Guid user) => new(new SignedIn(user),
            new CommunityAccessPolicy(new CommunityRepository(db), new SignedIn(user)), preview, repo, TimeProvider.System);
        var service = Service(admin);
        AssessmentPreviewInput calculation = new(rule, "100.01", [new(new(2027, 3, 1), "60"), new(new(2027, 4, 1), "40.01")]);
        var shown = (await preview.PreviewAsync(community, calculation, default)).Value!;
        var input = new AgreementInput(Guid.NewGuid(), new(2027, 2, 1), "Acta 1", "Façana", shown.Fingerprint, calculation);
        Assert.Equal(Failure.NotFound, (await Service(member).ConfirmAsync(community, input, default)).Error);
        Assert.Equal(Failure.NotFound, (await service.ConfirmAsync(other, input, default)).Error);
        Assert.Equal(Failure.Conflict, (await service.ConfirmAsync(community, input with { Fingerprint = new string('0', 64) }, default)).Error);
        Assert.Equal(input.RequestId, (await service.ConfirmAsync(community, input, default)).Value);
        Assert.Equal(input.RequestId, (await service.ConfirmAsync(community, input, default)).Value);
        Assert.Equal(Failure.Conflict, (await service.ConfirmAsync(community, input with { Concept = "Altres" }, default)).Error);
        Assert.Equal(AllocationWriteStatus.Updated, await Revise(2, "Regla modificada"));
        Assert.Equal(Failure.Conflict, (await service.ConfirmAsync(community, input with { RequestId = Guid.NewGuid() }, default)).Error);
        var saved = (await service.GetAsync(community, input.RequestId, default)).Value!;
        Assert.Equal("Escala", saved.Snapshot.Allocation.RuleName);
        Assert.Equal(1, saved.Snapshot.Allocation.RuleVersion);
        Assert.Equal("100.01", Assert.Single(saved.Snapshot.Allocation.Shares).Amount);
        Assert.Equal(shown.Installments, saved.Snapshot.Installments);
        Assert.Equal(admin, saved.Actor);
        Assert.Single((await service.ListAsync(community, 1, default)).Value!.Items);
        Assert.Equal(Failure.NotFound, (await Service(member).GetAsync(community, input.RequestId, default)).Error);
        Assert.False(saved.InstallmentsGenerated);
        Assert.Equal(Failure.NotFound, (await Service(member).GenerateAsync(community, input.RequestId, default)).Error);
        Assert.Equal(Failure.NotFound, (await service.GenerateAsync(other, input.RequestId, default)).Error);
        async Task<Outcome<bool>> Generate()
        {
            await using var connection = fixture.Context();
            var generator = new AssessmentAgreementService(account, new CommunityAccessPolicy(new CommunityRepository(connection), account),
                preview, new AssessmentAgreementRepository(connection), TimeProvider.System);
            return await generator.GenerateAsync(community, input.RequestId, default);
        }
        var concurrent = await Task.WhenAll(Generate(), Generate());
        Assert.All(concurrent, r => Assert.Null(r.Error));
        Assert.True((await service.GetAsync(community, input.RequestId, default)).Value!.InstallmentsGenerated);
        Assert.Equal("60.00", Assert.Single((await service.InstallmentAsync(community, input.RequestId, 1, default)).Value!).Amount);
        Assert.Equal("40.01", Assert.Single((await service.InstallmentAsync(community, input.RequestId, 2, default)).Value!).Amount);
        Assert.Equal(Failure.NotFound, (await service.InstallmentAsync(community, input.RequestId, 3, default)).Error);
        Assert.Equal(Failure.NotFound, (await Service(member).InstallmentAsync(community, input.RequestId, 1, default)).Error);
        var mutation = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM assessment_property_installments WHERE agreement={input.RequestId}"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, mutation.SqlState);
        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM assessment_agreements WHERE community={community}"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, denied.SqlState);
    }
}
