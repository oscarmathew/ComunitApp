using ComunitApp.Application.Allocation;
using ComunitApp.Application.Assessments;
using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Ownerships;
using ComunitApp.Domain.People;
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
        var additional = Guid.NewGuid();
        db.Properties.Add(new Property(community, additional, "2-1", PropertyKind.Residential));
        await db.SaveChangesAsync();
        Assert.Equal(AllocationWriteStatus.Updated, await rules.AppendAsAdministratorAsync(
            new(community, rule, Guid.NewGuid(), 3, "Dues finques", AllocationMethod.Equal, null, [property, additional], "Acord", admin, DateTimeOffset.UtcNow),
            2, admin, default));
        var may = new DateOnly(2027, 5, 1);
        var small = new AssessmentPreviewInput(rule, "0.03", [new(may, "0.01"), new(may, "0.02")]);
        var smallSnapshot = (await preview.PreviewAsync(community, small, default)).Value!;
        var sameDayAgreement = Guid.NewGuid();
        Assert.Null((await service.ConfirmAsync(community, input with { RequestId = sameDayAgreement, Calculation = small, Fingerprint = smallSnapshot.Fingerprint }, default)).Error);
        Assert.Null((await service.GenerateAsync(community, sameDayAgreement, default)).Error);
        await VerifyLinkedReceipts(fixture, service, community, property, input.RequestId, admin, member, other, sameDayAgreement, additional);
        var mutation = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM assessment_property_installments WHERE agreement={input.RequestId}"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, mutation.SqlState);
        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM assessment_agreements WHERE community={community}"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, denied.SqlState);
    }
    private static async Task VerifyLinkedReceipts(ContractDatabase fixture, AssessmentAgreementService service, Guid community,
        Guid property, Guid agreement, Guid admin, Guid member, Guid other, Guid sameDayAgreement, Guid zeroProperty)
    {
        await using var db = fixture.Context();
        var buyer = new Person(community, Guid.NewGuid(), "Entrant", null);
        var seller = new Person(community, Guid.NewGuid(), "Sortint", null);
        db.People.AddRange(buyer, seller);
        var old = new Ownership(community, Guid.NewGuid(), property, seller.Id, new(2025, 1, 1), admin, DateTimeOffset.UtcNow);
        old.End(new(2027, 3, 14), admin, DateTimeOffset.UtcNow);
        var next = new Ownership(community, Guid.NewGuid(), property, buyer.Id, new(2027, 3, 15), admin, DateTimeOffset.UtcNow);
        db.Ownerships.AddRange(old, next);
        await db.SaveChangesAsync();
        var receipts = new ReceiptRepository(db);
        Assert.Equal(Failure.NotFound, (await receipts.IssueInstallmentAsync(community, property, agreement, 1, old.Id, member, default)).Error);
        Assert.Equal(Failure.NotFound, (await receipts.IssueInstallmentAsync(other, property, agreement, 1, old.Id, admin, default)).Error);
        Assert.Equal(Failure.Conflict, (await receipts.IssueInstallmentAsync(community, property, agreement, 1, Guid.NewGuid(), admin, default)).Error);
        async Task<Outcome<ReceiptRow>> Issue()
        {
            await using var connection = fixture.Context();
            return await new ReceiptRepository(connection).IssueInstallmentAsync(community, property, agreement, 1, old.Id, admin, default);
        }
        var issued = await Task.WhenAll(Issue(), Issue());
        var receipt = Assert.Single(issued, r => r.Error is null).Value!;
        Assert.Single(issued, r => r.Error == Failure.Conflict);
        Assert.Equal(("Acta 1", new DateOnly(2027, 3, 1), "60.00", "Sortint"), (receipt.Reference, receipt.DueDate, receipt.Amount, receipt.PayerName));
        var march = new ReceiptInput(receipt.Reference, receipt.DueDate, receipt.Amount, next.Id, 0, null);
        Assert.Equal(Failure.Conflict, (await receipts.RecordAsync(community, property, admin, null, march, default)).Error);
        Assert.Null((await receipts.RecordAsync(community, property, admin, receipt.Id, march with { ExpectedVersion = 1, Reason = "Acord de venda" }, default)).Error);
        var status = Assert.Single((await service.InstallmentAsync(community, agreement, 1, default)).Value!);
        Assert.Equal(receipt.Id, status.ReceiptId);
        Assert.Equal("Entrant", status.PayerName);
        // A shared date and reference may identify two different approved installments.
        var firstMay = await receipts.IssueInstallmentAsync(community, property, sameDayAgreement, 1, next.Id, admin, default);
        var secondMay = await receipts.IssueInstallmentAsync(community, property, sameDayAgreement, 2, next.Id, admin, default);
        Assert.Null(firstMay.Error);
        Assert.Null(secondMay.Error);
        Assert.NotEqual(firstMay.Value!.Id, secondMay.Value!.Id);
        Assert.Equal(Failure.Invalid, (await receipts.IssueInstallmentAsync(community, zeroProperty, sameDayAgreement, 1, next.Id, admin, default)).Error);
        var april = march with { DueDate = new(2027, 4, 1), Amount = "40.01" };
        Assert.Null((await receipts.RecordAsync(community, property, admin, null, april, default)).Error);
        Assert.Equal(Failure.Conflict, (await receipts.IssueInstallmentAsync(community, property, agreement, 2, next.Id, admin, default)).Error);
        Assert.Null(Assert.Single((await service.InstallmentAsync(community, agreement, 2, default)).Value!).ReceiptId);
    }

}
