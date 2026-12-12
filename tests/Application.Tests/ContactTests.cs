using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Contacts;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Communities;
using NSubstitute;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class ContactTests
{
    private static (ContactService Service, IContactRepository Repository, ICommunityAccessPolicy Access, Guid User) Create()
    {
        var user = Guid.NewGuid();
        var current = Substitute.For<ICurrentAccount>(); current.UserId.Returns(user);
        var repository = Substitute.For<IContactRepository>();
        var access = Substitute.For<ICommunityAccessPolicy>();
        return (new ContactService(repository, access, current, TimeProvider.System), repository, access, user);
    }

    [Fact]
    public void ContactNormalizesOptionalFields()
    {
        var contact = new Contact(Guid.NewGuid(), Guid.NewGuid(), " Joan ", " Lampista ", " ", " joan@example.test ", "");
        Assert.Equal("Joan", contact.Name);
        Assert.Equal("Lampista", contact.Trade);
        Assert.Null(contact.Phone);
        Assert.Equal("joan@example.test", contact.Email);
        Assert.Null(contact.Notes);
    }

    [Theory]
    [InlineData("", "Lampista", null, null)]
    [InlineData("Joan", " ", null, null)]
    [InlineData("Joan", "Lampista", "abc", null)]
    [InlineData("Joan", "Lampista", null, "no-email")]
    public void ContactRejectsInvalidDetails(string name, string trade, string? phone, string? email) =>
        Assert.Throws<DomainRuleException>(() => new Contact(Guid.NewGuid(), Guid.NewGuid(), name, trade, phone, email, null));

    [Fact]
    public async Task CreateRequiresAdministration()
    {
        var (service, repository, access, _) = Create();
        access.CanAdministerAsync(Arg.Any<Guid>(), default).Returns(false);
        var result = await service.CreateAsync(Guid.NewGuid(), new("Joan", "Lampista", null, null, null), default);
        Assert.Equal(Failure.NotFound, result.Error);
        await repository.DidNotReceiveWithAnyArgs().AddAsAdministratorAsync(default!, default, default);
    }

    [Fact]
    public async Task CreateRejectsInvalidInputBeforeRepository()
    {
        var (service, repository, access, _) = Create();
        access.CanAdministerAsync(Arg.Any<Guid>(), default).Returns(true);
        var result = await service.CreateAsync(Guid.NewGuid(), new("Joan", "Lampista", "telefon", null, null), default);
        Assert.Equal(Failure.Invalid, result.Error);
        Assert.Contains("contact.phone.invalid", result.ValidationErrors!["Phone"]);
        await repository.DidNotReceiveWithAnyArgs().AddAsAdministratorAsync(default!, default, default);
    }

    [Fact]
    public async Task CreateStoresTrimmedContact()
    {
        var (service, repository, access, user) = Create();
        var community = Guid.NewGuid();
        access.CanAdministerAsync(community, default).Returns(true);
        repository.AddAsAdministratorAsync(Arg.Any<Contact>(), user, default).Returns(ContactWriteStatus.Updated);
        var result = await service.CreateAsync(community, new(" Joan ", " Lampista ", "+34 600 000 000", null, null), default);
        Assert.Null(result.Error);
        Assert.Equal("Joan", result.Value!.Name);
        await repository.Received().AddAsAdministratorAsync(
            Arg.Is<Contact>(c => c.CommunityId == community && c.Trade == "Lampista"), user, default);
    }

    [Theory]
    [InlineData(ContactWriteStatus.Conflict, Failure.Conflict)]
    [InlineData(ContactWriteStatus.NotFound, Failure.NotFound)]
    public async Task UpdateMapsRepositoryStatus(ContactWriteStatus status, Failure expected)
    {
        var (service, repository, _, user) = Create();
        repository.UpdateAsAdministratorAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), user, Arg.Any<ContactInput>(), default)
            .Returns(status);
        var result = await service.UpdateAsync(Guid.NewGuid(), Guid.NewGuid(), new("Joan", "Lampista", null, null, null, 2), default);
        Assert.Equal(expected, result.Error);
    }

    [Theory]
    [InlineData(ContactWriteStatus.Updated, null)]
    [InlineData(ContactWriteStatus.Conflict, Failure.Conflict)]
    [InlineData(ContactWriteStatus.NotFound, Failure.NotFound)]
    [InlineData(ContactWriteStatus.Archived, Failure.Invalid)]
    public async Task SetPreferredMapsRepositoryStatus(ContactWriteStatus status, Failure? expected)
    {
        var (service, repository, _, user) = Create();
        repository.SetPreferredAsAdministratorAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), user, true, 3, default).Returns(status);
        var result = await service.SetPreferredAsync(Guid.NewGuid(), Guid.NewGuid(), true, 3, default);
        Assert.Equal(expected, result.Error);
    }

    [Fact]
    public async Task ListPassesPreferredOnlyFilter()
    {
        var (service, repository, access, _) = Create();
        var community = Guid.NewGuid();
        access.CanReadAsync(community, default).Returns(true);
        repository.ListAsync(community, Arg.Any<PageQuery>(), false, true, default).Returns([]);
        var result = await service.ListAsync(community, new PageQuery(), false, true, default);
        Assert.Null(result.Error);
        await repository.Received().ListAsync(community, Arg.Any<PageQuery>(), false, true, default);
    }

    [Fact]
    public async Task ListRequiresReadAccess()
    {
        var (service, repository, access, _) = Create();
        access.CanReadAsync(Arg.Any<Guid>(), default).Returns(false);
        var result = await service.ListAsync(Guid.NewGuid(), new PageQuery(), false, false, default);
        Assert.Equal(Failure.NotFound, result.Error);
        await repository.DidNotReceiveWithAnyArgs().ListAsync(default, default!, default, default, default);
    }

    [Fact]
    public async Task ArchiveRecordsContactAuditTarget()
    {
        var (service, repository, _, user) = Create();
        repository.SetArchivedAsAdministratorAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), user, true, Arg.Any<ArchiveInput>(),
            Arg.Any<DateTimeOffset>(), default).Returns(ArchiveStatus.Updated);
        var result = await service.SetArchivedAsync(Guid.NewGuid(), Guid.NewGuid(), true, new(1, " Ja no treballa "), default);
        Assert.Null(result.Error);
        await repository.Received().SetArchivedAsAdministratorAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), user, true,
            new ArchiveInput(1, "Ja no treballa"), Arg.Any<DateTimeOffset>(), default);
        Assert.NotNull(new ArchiveAudit(Guid.NewGuid(), ArchiveAudit.ContactTarget, Guid.NewGuid(), 2, ArchiveAudit.Archived,
            Guid.NewGuid(), DateTimeOffset.UtcNow, "Motiu"));
    }
}
