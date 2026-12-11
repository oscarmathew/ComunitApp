using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.People;

namespace ComunitApp.Application.People;

public sealed class PersonService(IPersonRepository people, ICommunityAccessPolicy access, ICurrentAccount current,
    TimeProvider time) : BaseLogic(current)
{
    public async Task<Outcome<IReadOnlyList<PersonDetails>>> ListAsync(Guid communityId, PageQuery page,
        CancellationToken cancellationToken, bool includeArchived = false)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(communityId, cancellationToken))
            return Outcome<IReadOnlyList<PersonDetails>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<IReadOnlyList<PersonDetails>, PageQuery>(new PageQueryValidator("name", "email"), page);
        if (invalid is not null) return invalid;
        return Outcome<IReadOnlyList<PersonDetails>>.Success(
            await people.ListAsAdministratorAsync(communityId, CurrentUserId.Value, page, cancellationToken, includeArchived));
    }

    public async Task<Outcome<bool>> SetArchivedAsync(Guid communityId, Guid personId, bool archived, ArchiveInput input,
        CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<bool>.Fail(Failure.Unauthorized);
        var invalid = Validation.Check<bool, ArchiveInput>(new ArchiveInputValidator(), input);
        if (invalid is not null) return invalid;
        var status = await people.SetArchivedAsAdministratorAsync(communityId, personId, CurrentUserId.Value, archived,
            input with { Reason = input.Reason.Trim() }, time.GetUtcNow(), cancellationToken);
        return ArchiveOutcome.From(status, "person.archive.inUse");
    }

    public async Task<Outcome<PersonDetails>> GetAsync(Guid communityId, Guid personId, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<PersonDetails>.Fail(Failure.Unauthorized);
        var person = await people.GetAsAdministratorAsync(communityId, personId, CurrentUserId.Value, cancellationToken);
        return person is null ? Outcome<PersonDetails>.Fail(Failure.NotFound) : Outcome<PersonDetails>.Success(person);
    }

    public async Task<Outcome<PersonDetails>> CreateAsync(Guid communityId, PersonInput input, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(communityId, cancellationToken))
            return Outcome<PersonDetails>.Fail(Failure.NotFound);
        var invalid = Validation.Check<PersonDetails, PersonInput>(new PersonInputValidator(), input);
        if (invalid is not null) return invalid;
        var person = new Person(communityId, Guid.NewGuid(), input.Name, input.Email);
        var status = await people.AddAsAdministratorAsync(person, CurrentUserId.Value, cancellationToken);
        return status switch
        {
            PersonWriteStatus.Updated => Outcome<PersonDetails>.Success(new(person.Id, person.Name, person.Email, person.Version)),
            PersonWriteStatus.DuplicateName => Outcome<PersonDetails>.Invalid("name", "person.name.duplicate"),
            _ => Outcome<PersonDetails>.Fail(Failure.NotFound),
        };
    }

    public async Task<Outcome<PersonDetails>> UpdateAsync(Guid communityId, Guid personId, PersonInput input,
        CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<PersonDetails>.Fail(Failure.Unauthorized);
        var invalid = Validation.Check<PersonDetails, PersonInput>(new PersonInputValidator(), input);
        if (invalid is not null) return invalid;
        var status = await people.UpdateAsAdministratorAsync(communityId, personId, CurrentUserId.Value, input, cancellationToken);
        return status switch
        {
            PersonWriteStatus.Updated => Outcome<PersonDetails>.Success(new(personId, input.Name.Trim(),
                string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim(), input.Version + 1)),
            PersonWriteStatus.DuplicateName => Outcome<PersonDetails>.Invalid("name", "person.name.duplicate"),
            PersonWriteStatus.Conflict => Outcome<PersonDetails>.Fail(Failure.Conflict),
            _ => Outcome<PersonDetails>.Fail(Failure.NotFound),
        };
    }
}
