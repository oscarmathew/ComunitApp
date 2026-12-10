using ComunitApp.Application.Allocation;
using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Communities;
using NSubstitute;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class AllocationRuleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void LargestRemainderKeepsExactTotalAndBreaksTiesDeterministically()
    {
        var a = new AllocationShareInput(Guid.NewGuid(), "1A", 1); var b = new AllocationShareInput(Guid.NewGuid(), "1B", 1);
        var c = new AllocationShareInput(Guid.NewGuid(), "1C", 1);
        var shares = AllocationCalculator.Split(100m, [c, b, a]);
        Assert.Equal(100m, shares.Sum(share => share.Amount));
        Assert.Equal(33.34m, shares.Single(share => share.PropertyId == a.PropertyId).Amount);
        Assert.Equal(33.33m, shares.Single(share => share.PropertyId == b.PropertyId).Amount);
        Assert.Equal(33.33m, shares.Single(share => share.PropertyId == c.PropertyId).Amount);
    }

    [Fact]
    public void CoefficientWeightsAreNormalizedAmongParticipants()
    {
        var shares = AllocationCalculator.Split(10.01m, [new(Guid.NewGuid(), "A", 12.5m), new(Guid.NewGuid(), "B", 12.5m), new(Guid.NewGuid(), "C", 25m)]);
        Assert.Equal(10.01m, shares.Sum(share => share.Amount));
        Assert.Equal([2.50m, 2.50m, 5.01m], shares.Select(share => share.Amount));
    }

    [Theory]
    [InlineData("0")] [InlineData("1.001")] [InlineData("-1")] [InlineData("1,5")] [InlineData("1e3")] [InlineData("")]
    public void InvalidAmountsAreRejected(string amount) => Assert.False(AllocationRuleService.TryParseAmount(amount, out _));

    [Fact]
    public void ZeroWeightsAndInvalidParticipantsAreRejected()
    {
        Assert.Throws<DomainRuleException>(() => AllocationCalculator.Split(1m, [new(Guid.NewGuid(), "A", 0)]));
        Assert.Throws<DomainRuleException>(() => AllocationCalculator.Split(1m, [new(Guid.NewGuid(), "A", decimal.MaxValue)]));
        var id = Guid.NewGuid();
        Assert.Throws<DomainRuleException>(() => AllocationCalculator.Split(1m, [new(id, "A", 1), new(id, "B", 1)]));
        Assert.Throws<DomainRuleException>(() => new AllocationRuleRevision(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, "Rule",
            AllocationMethod.Equal, null, [], "Setup", Guid.NewGuid(), Now));
    }

    [Fact]
    public void ArchiveStateFollowsLatestAuditBeforeInstant()
    {
        var archived = Now.AddDays(-10); var restored = Now.AddDays(-2);
        (string, DateTimeOffset, long)[] audits = [(ArchiveAudit.Archived, archived, 2), (ArchiveAudit.Restored, restored, 3)];
        Assert.False(AllocationCalculator.IsArchivedAt(audits, archived.AddTicks(-1)));
        Assert.True(AllocationCalculator.IsArchivedAt(audits, archived));
        Assert.True(AllocationCalculator.IsArchivedAt(audits, restored.AddTicks(-1)));
        Assert.False(AllocationCalculator.IsArchivedAt(audits, Now));
    }

    [Fact]
    public async Task CreateCarriesActorReasonAndControlledTime()
    {
        var (repository, service, community, user) = Setup();
        var property = Guid.NewGuid();
        repository.AppendAsAdministratorAsync(Arg.Any<AllocationRuleRevision>(), 0, user, default).Returns(AllocationWriteStatus.Updated);
        var result = await service.CreateAsync(community, new(" Ascensor ", "Equal", null, [property], " Acord ", 0), default);
        Assert.Null(result.Error);
        await repository.Received().AppendAsAdministratorAsync(Arg.Is<AllocationRuleRevision>(r => r.Name == "Ascensor" && r.Reason == "Acord" &&
            r.Version == 1 && r.ChangedByUserId == user && r.EffectiveFrom == Now && r.Participants.Single().PropertyId == property), 0, user, default);
        repository.AppendAsAdministratorAsync(Arg.Any<AllocationRuleRevision>(), 0, user, default).Returns(AllocationWriteStatus.NameInUse);
        Assert.Equal(Failure.Invalid, (await service.CreateAsync(community, new("Ascensor", "Equal", null, [property], "Acord", 0), default)).Error);
        Assert.Equal(Failure.Invalid, (await service.CreateAsync(community, new("X", "1", null, [property], "Acord", 0), default)).Error);
        Assert.Equal(Failure.Invalid, (await service.CreateAsync(community, new("X", "Equal", null, [property, property], "Acord", 0), default)).Error);
    }

    [Fact]
    public async Task StaleVersionConflicts()
    {
        var (repository, service, community, user) = Setup();
        var rule = Guid.NewGuid(); var property = Guid.NewGuid();
        repository.GetAsAdministratorAsync(community, rule, user, default).Returns(new AllocationRuleDetails(rule, "R", "Equal", null, [property], 2, Now));
        Assert.Equal(Failure.Conflict, (await service.ChangeAsync(community, rule, new("R", "Coefficient", null, [property], "Canvi", 1), default)).Error);
        await repository.DidNotReceive().AppendAsAdministratorAsync(Arg.Any<AllocationRuleRevision>(), Arg.Any<long>(), user, default);
    }

    [Fact]
    public async Task PreviewExcludesArchivedAndRequiresCoefficients()
    {
        var (repository, service, community, user) = Setup();
        var rule = Guid.NewGuid(); var active = Guid.NewGuid(); var archived = Guid.NewGuid(); var other = Guid.NewGuid();
        repository.PreviewDataAsAdministratorAsync(community, rule, Now, user, default).Returns(new AllocationPreviewData(AllocationMethod.Coefficient,
            [new(active, "1A", false, 30m), new(other, "1B", false, 10m), new(archived, "1C", true, null)]));
        var preview = (await service.PreviewAsync(community, rule, new("100", null), default)).Value!;
        Assert.Equal(["75.00", "25.00"], preview.Shares.Select(share => share.Amount));
        Assert.Equal(archived, preview.Excluded.Single().PropertyId);
        repository.PreviewDataAsAdministratorAsync(community, rule, Now, user, default).Returns(new AllocationPreviewData(AllocationMethod.Coefficient,
            [new(active, "1A", false, 30m), new(other, "1B", false, null)]));
        var incomplete = await service.PreviewAsync(community, rule, new("100", null), default);
        Assert.Equal("allocation.coefficients.incomplete", incomplete.ValidationErrors!["participants"].Single());
    }

    [Fact]
    public void SameInstantArchiveTransitionsFollowVersionAndLargeWeightsRemainExact()
    {
        Assert.False(AllocationCalculator.IsArchivedAt([(ArchiveAudit.Archived, Now, 2), (ArchiveAudit.Restored, Now, 3)], Now));
        Assert.True(AllocationCalculator.IsArchivedAt([(ArchiveAudit.Restored, Now, 3), (ArchiveAudit.Archived, Now, 4)], Now));
        const decimal maximum = 9999999999999999999999.999999m;
        var shares = AllocationCalculator.Split(999999999999.99m, [new(Guid.NewGuid(), "A", maximum), new(Guid.NewGuid(), "B", maximum)]);
        Assert.Equal(999999999999.99m, shares.Sum(share => share.Amount));
        Assert.Equal(500000000000.00m, shares[0].Amount);
    }

    private static (IAllocationRuleRepository, AllocationRuleService, Guid, Guid) Setup()
    {
        var repository = Substitute.For<IAllocationRuleRepository>(); var current = Substitute.For<ICurrentAccount>();
        var user = Guid.NewGuid(); current.UserId.Returns(user);
        return (repository, new AllocationRuleService(repository, current, new FixedTime()), Guid.NewGuid(), user);
    }

    private sealed class FixedTime : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
}
