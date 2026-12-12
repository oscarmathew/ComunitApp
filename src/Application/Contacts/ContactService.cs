using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Communities;
using FluentValidation;

namespace ComunitApp.Application.Contacts;

public sealed record ContactDetails(Guid Id, string Name, string Trade, string? Phone, string? Email, string? Notes,
    long Version = 1, bool IsArchived = false, bool IsPreferred = false);
public sealed record ContactInput(string Name, string Trade, string? Phone, string? Email, string? Notes, long Version = 1);
public sealed record ContactPreferenceInput(bool Preferred, long Version);
public enum ContactWriteStatus { NotFound, Updated, Conflict, Archived }

public interface IContactRepository
{
    Task<IReadOnlyList<ContactDetails>> ListAsync(Guid communityId, PageQuery page, bool includeArchived, bool preferredOnly,
        CancellationToken cancellationToken);
    Task<ContactDetails?> GetAsync(Guid communityId, Guid contactId, CancellationToken cancellationToken);
    Task<ContactWriteStatus> AddAsAdministratorAsync(Contact contact, Guid userId, CancellationToken cancellationToken);
    Task<ContactWriteStatus> UpdateAsAdministratorAsync(Guid communityId, Guid contactId, Guid userId,
        ContactInput input, CancellationToken cancellationToken);
    Task<ArchiveStatus> SetArchivedAsAdministratorAsync(Guid communityId, Guid contactId, Guid userId, bool archived,
        ArchiveInput input, DateTimeOffset at, CancellationToken cancellationToken);
    Task<ContactWriteStatus> SetPreferredAsAdministratorAsync(Guid communityId, Guid contactId, Guid userId, bool preferred,
        long version, CancellationToken cancellationToken);
}

public sealed class ContactInputValidator : AbstractValidator<ContactInput>
{
    public ContactInputValidator()
    {
        RuleFor(input => input.Name).Must(Contact.ValidName).WithErrorCode("contact.name.invalid");
        RuleFor(input => input.Trade).Must(Contact.ValidTrade).WithErrorCode("contact.trade.invalid");
        RuleFor(input => input.Phone).Must(Contact.ValidPhone).WithErrorCode("contact.phone.invalid");
        RuleFor(input => input.Email).Must(Contact.ValidEmail).WithErrorCode("contact.email.invalid");
        RuleFor(input => input.Notes).Must(Contact.ValidNotes).WithErrorCode("contact.notes.invalid");
        RuleFor(input => input.Version).InclusiveBetween(1, long.MaxValue - 1).WithErrorCode("version.invalid");
    }
}

public sealed class ContactService(IContactRepository contacts, ICommunityAccessPolicy access, ICurrentAccount current,
    TimeProvider time) : BaseLogic(current)
{
    public async Task<Outcome<IReadOnlyList<ContactDetails>>> ListAsync(Guid communityId, PageQuery page,
        bool includeArchived, bool preferredOnly, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(communityId, cancellationToken))
            return Outcome<IReadOnlyList<ContactDetails>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<IReadOnlyList<ContactDetails>, PageQuery>(new PageQueryValidator("name", "trade"), page);
        if (invalid is not null) return invalid;
        return Outcome<IReadOnlyList<ContactDetails>>.Success(
            await contacts.ListAsync(communityId, page, includeArchived, preferredOnly, cancellationToken));
    }

    public async Task<Outcome<ContactDetails>> GetAsync(Guid communityId, Guid contactId, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(communityId, cancellationToken)) return Outcome<ContactDetails>.Fail(Failure.NotFound);
        var contact = await contacts.GetAsync(communityId, contactId, cancellationToken);
        return contact is null ? Outcome<ContactDetails>.Fail(Failure.NotFound) : Outcome<ContactDetails>.Success(contact);
    }

    public async Task<Outcome<ContactDetails>> CreateAsync(Guid communityId, ContactInput input, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(communityId, cancellationToken))
            return Outcome<ContactDetails>.Fail(Failure.NotFound);
        var invalid = Validation.Check<ContactDetails, ContactInput>(new ContactInputValidator(), input);
        if (invalid is not null) return invalid;
        var contact = new Contact(communityId, Guid.NewGuid(), input.Name, input.Trade, input.Phone, input.Email, input.Notes);
        var status = await contacts.AddAsAdministratorAsync(contact, CurrentUserId.Value, cancellationToken);
        return status == ContactWriteStatus.Updated
            ? Outcome<ContactDetails>.Success(Map(contact))
            : Outcome<ContactDetails>.Fail(Failure.NotFound);
    }

    public async Task<Outcome<ContactDetails>> UpdateAsync(Guid communityId, Guid contactId, ContactInput input,
        CancellationToken cancellationToken)
    {
        var invalid = Validation.Check<ContactDetails, ContactInput>(new ContactInputValidator(), input);
        if (invalid is not null) return invalid;
        if (!CurrentUserId.HasValue) return Outcome<ContactDetails>.Fail(Failure.Unauthorized);
        var status = await contacts.UpdateAsAdministratorAsync(communityId, contactId, CurrentUserId.Value, input, cancellationToken);
        if (status != ContactWriteStatus.Updated)
            return Outcome<ContactDetails>.Fail(status == ContactWriteStatus.Conflict ? Failure.Conflict : Failure.NotFound);
        var normalized = new Contact(communityId, contactId, input.Name, input.Trade, input.Phone, input.Email, input.Notes);
        return Outcome<ContactDetails>.Success(Map(normalized) with { Version = input.Version + 1 });
    }

    public async Task<Outcome<bool>> SetArchivedAsync(Guid communityId, Guid contactId, bool archived, ArchiveInput input,
        CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<bool>.Fail(Failure.Unauthorized);
        var invalid = Validation.Check<bool, ArchiveInput>(new ArchiveInputValidator(), input);
        if (invalid is not null) return invalid;
        var status = await contacts.SetArchivedAsAdministratorAsync(communityId, contactId, CurrentUserId.Value, archived,
            input with { Reason = input.Reason.Trim() }, time.GetUtcNow(), cancellationToken);
        return ArchiveOutcome.From(status, "contact.archive.inUse");
    }

    public async Task<Outcome<bool>> SetPreferredAsync(Guid communityId, Guid contactId, bool preferred, long version,
        CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<bool>.Fail(Failure.Unauthorized);
        if (version < 1 || version == long.MaxValue) return Outcome<bool>.Invalid("version", "version.invalid");
        var status = await contacts.SetPreferredAsAdministratorAsync(communityId, contactId, CurrentUserId.Value, preferred,
            version, cancellationToken);
        return status switch
        {
            ContactWriteStatus.Updated => Outcome<bool>.Success(true),
            ContactWriteStatus.Conflict => Outcome<bool>.Fail(Failure.Conflict),
            ContactWriteStatus.Archived => Outcome<bool>.Invalid("preferred", "contact.preferred.archived"),
            _ => Outcome<bool>.Fail(Failure.NotFound),
        };
    }

    private static ContactDetails Map(Contact c) =>
        new(c.Id, c.Name, c.Trade, c.Phone, c.Email, c.Notes, c.Version, c.IsArchived, c.IsPreferred);
}
