using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;

namespace ComunitApp.Application.People;

public sealed record PersonOwnershipDetails(Guid Id, Guid PropertyId, string PropertyName, string PropertyKind,
    DateOnly ValidFrom, DateOnly? ValidTo, bool IsSuperseded);

public interface IPersonOwnershipReader
{
    Task<IReadOnlyList<PersonOwnershipDetails>> ListAsAdministratorAsync(Guid communityId, Guid personId,
        Guid userId, PageQuery page, CancellationToken cancellationToken);
}

public sealed class PersonOwnershipService(IPersonOwnershipReader reader, IPersonRepository people, ICurrentAccount current)
    : BaseLogic(current)
{
    public async Task<Outcome<IReadOnlyList<PersonOwnershipDetails>>> ListAsync(Guid communityId, Guid personId,
        PageQuery page, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<IReadOnlyList<PersonOwnershipDetails>>.Fail(Failure.Unauthorized);
        if (await people.GetAsAdministratorAsync(communityId, personId, CurrentUserId.Value, cancellationToken) is null)
            return Outcome<IReadOnlyList<PersonOwnershipDetails>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<IReadOnlyList<PersonOwnershipDetails>, PageQuery>(new PageQueryValidator("name", "kind", "validFrom", "validTo", "status"), page);
        if (invalid is not null) return invalid;
        return Outcome<IReadOnlyList<PersonOwnershipDetails>>.Success(await reader.ListAsAdministratorAsync(
            communityId, personId, CurrentUserId.Value, page, cancellationToken));
    }
}
