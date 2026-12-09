using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Application.People;
using ComunitApp.Application.Properties;
using ComunitApp.Domain.Communities;
using NSubstitute;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class ArchiveTests
{
    [Fact]
    public void ArchiveAuditRequiresReasonActorAndUtc()
    {
        var community = Guid.NewGuid(); var target = Guid.NewGuid(); var actor = Guid.NewGuid();
        var audit = new ArchiveAudit(community, ArchiveAudit.PersonTarget, target, 2, ArchiveAudit.Archived, actor,
            DateTimeOffset.UtcNow, " Baixa ");
        Assert.Equal("Baixa", audit.Reason);
        Assert.Throws<DomainRuleException>(() => new ArchiveAudit(community, ArchiveAudit.PersonTarget, target, 2,
            ArchiveAudit.Archived, actor, DateTimeOffset.UtcNow, " "));
        Assert.Throws<DomainRuleException>(() => new ArchiveAudit(community, "Expense", target, 2,
            ArchiveAudit.Archived, actor, DateTimeOffset.UtcNow, "Motiu"));
        Assert.Throws<DomainRuleException>(() => new ArchiveAudit(community, ArchiveAudit.PersonTarget, target, 2,
            ArchiveAudit.Archived, actor, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(1)), "Motiu"));
    }

    [Fact]
    public async Task ArchiveWithoutReasonIsRejectedBeforeRepository()
    {
        var current = Substitute.For<ICurrentAccount>(); current.UserId.Returns(Guid.NewGuid());
        var repository = Substitute.For<IPersonRepository>();
        var service = new PersonService(repository, Substitute.For<ICommunityAccessPolicy>(), current, TimeProvider.System);
        var result = await service.SetArchivedAsync(Guid.NewGuid(), Guid.NewGuid(), true, new(1, " "), default);
        Assert.Equal(Failure.Invalid, result.Error);
        await repository.DidNotReceiveWithAnyArgs().SetArchivedAsAdministratorAsync(default, default, default, default, default!, default, default);
    }

    [Theory]
    [InlineData(ArchiveStatus.Updated, null)]
    [InlineData(ArchiveStatus.Conflict, Failure.Conflict)]
    [InlineData(ArchiveStatus.NotFound, Failure.NotFound)]
    [InlineData(ArchiveStatus.InUse, Failure.Invalid)]
    public async Task PropertyArchiveMapsRepositoryStatus(ArchiveStatus status, Failure? expected)
    {
        var user = Guid.NewGuid(); var community = Guid.NewGuid(); var property = Guid.NewGuid();
        var current = Substitute.For<ICurrentAccount>(); current.UserId.Returns(user);
        var repository = Substitute.For<IPropertyRepository>();
        repository.SetArchivedAsAdministratorAsync(community, property, user, true, Arg.Any<ArchiveInput>(),
            Arg.Any<DateTimeOffset>(), default).Returns(status);
        var service = new PropertyService(repository, Substitute.For<ICommunityAccessPolicy>(), current, TimeProvider.System);
        var result = await service.SetArchivedAsync(community, property, true, new(3, " Venuda "), default);
        Assert.Equal(expected, result.Error);
        await repository.Received().SetArchivedAsAdministratorAsync(community, property, user, true,
            new ArchiveInput(3, "Venuda"), Arg.Any<DateTimeOffset>(), default);
        if (status == ArchiveStatus.InUse)
            Assert.Contains("property.archive.inUse", result.ValidationErrors!["archive"]);
    }
}
