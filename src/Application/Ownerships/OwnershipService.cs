using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Application.Properties;
using ComunitApp.Domain.Ownerships;

namespace ComunitApp.Application.Ownerships;

public sealed class OwnershipService(IOwnershipRepository ownerships, IPropertyRepository properties,
    ICommunityAccessPolicy access, ICurrentAccount current, TimeProvider time) : BaseLogic(current)
{
    public async Task<Outcome<IReadOnlyList<OwnershipDetails>>> ListAsync(Guid communityId, Guid propertyId,
        PageQuery page, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(communityId, cancellationToken) ||
            await properties.GetAsync(communityId, propertyId, cancellationToken) is null)
            return Outcome<IReadOnlyList<OwnershipDetails>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<IReadOnlyList<OwnershipDetails>, PageQuery>(new PageQueryValidator("name", "validFrom", "validTo"), page);
        if (invalid is not null) return invalid;
        return Outcome<IReadOnlyList<OwnershipDetails>>.Success(await ownerships.ListAsAdministratorAsync(
            communityId, propertyId, CurrentUserId.Value, page, cancellationToken));
    }

    public async Task<Outcome<OwnershipDetails>> GetAsync(Guid communityId, Guid propertyId, Guid ownershipId,
        CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<OwnershipDetails>.Fail(Failure.Unauthorized);
        var found = await ownerships.GetAsAdministratorAsync(communityId, propertyId, ownershipId,
            CurrentUserId.Value, cancellationToken);
        return found is null ? Outcome<OwnershipDetails>.Fail(Failure.NotFound) : Outcome<OwnershipDetails>.Success(found);
    }

    public async Task<Outcome<Guid>> CreateAsync(Guid communityId, Guid propertyId, OwnershipInput input,
        CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(communityId, cancellationToken) ||
            await properties.GetAsync(communityId, propertyId, cancellationToken) is null)
            return Outcome<Guid>.Fail(Failure.NotFound);
        var invalid = Validation.Check<Guid, OwnershipInput>(new OwnershipInputValidator(), input);
        if (invalid is not null) return invalid;
        var registeredAt = time.GetUtcNow();
        var ownership = new Ownership(communityId, Guid.NewGuid(), propertyId, input.PersonId, input.ValidFrom,
            CurrentUserId.Value, registeredAt);
        if (input.ValidTo.HasValue) ownership.End(input.ValidTo.Value, CurrentUserId.Value, registeredAt);
        var status = await ownerships.AddAsAdministratorAsync(ownership, CurrentUserId.Value, cancellationToken);
        return status switch
        {
            WriteStatus.Updated => Outcome<Guid>.Success(ownership.Id),
            WriteStatus.Conflict => Outcome<Guid>.Fail(Failure.Conflict),
            _ => Outcome<Guid>.Fail(Failure.NotFound),
        };
    }

    public async Task<Outcome<bool>> EndAsync(Guid communityId, Guid propertyId, Guid ownershipId,
        EndOwnershipInput input, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<bool>.Fail(Failure.Unauthorized);
        var found = await ownerships.GetAsAdministratorAsync(communityId, propertyId, ownershipId,
            CurrentUserId.Value, cancellationToken);
        if (found is null) return Outcome<bool>.Fail(Failure.NotFound);
        var invalid = Validation.Check<bool, EndOwnershipInput>(new EndOwnershipInputValidator(), input);
        if (invalid is not null) return invalid;
        if (!Ownership.ValidEnd(found.ValidFrom, input.ValidTo))
            return Outcome<bool>.Invalid("validTo", "ownership.end.invalid");
        if (found.IsSuperseded || found.ValidTo.HasValue) return Outcome<bool>.Fail(Failure.Conflict);
        var status = await ownerships.EndAsAdministratorAsync(communityId, propertyId, ownershipId,
            CurrentUserId.Value, input, time.GetUtcNow(), cancellationToken);
        return status switch
        {
            WriteStatus.Updated => Outcome<bool>.Success(true),
            WriteStatus.Conflict => Outcome<bool>.Fail(Failure.Conflict),
            _ => Outcome<bool>.Fail(Failure.NotFound),
        };
    }
    public async Task<Outcome<Guid>> CorrectAsync(Guid communityId, Guid propertyId, Guid ownershipId,
        CorrectOwnershipInput input, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<Guid>.Fail(Failure.Unauthorized);
        var original = await ownerships.GetAsAdministratorAsync(communityId, propertyId, ownershipId,
            CurrentUserId.Value, cancellationToken);
        if (original is null) return Outcome<Guid>.Fail(Failure.NotFound);
        var invalid = Validation.Check<Guid, CorrectOwnershipInput>(new CorrectOwnershipInputValidator(), input);
        if (invalid is not null) return invalid;
        if (original.IsSuperseded || original.Version != input.Version) return Outcome<Guid>.Fail(Failure.Conflict);
        if (original.PersonId == input.PersonId && original.ValidFrom == input.ValidFrom && original.ValidTo == input.ValidTo)
            return Outcome<Guid>.Invalid("correction", "ownership.correction.unchanged");
        var now = time.GetUtcNow();
        var replacement = new Ownership(communityId, Guid.NewGuid(), propertyId, input.PersonId, input.ValidFrom,
            CurrentUserId.Value, now);
        if (input.ValidTo.HasValue) replacement.End(input.ValidTo.Value, CurrentUserId.Value, now);
        var status = await ownerships.CorrectAsAdministratorAsync(replacement, ownershipId, input.Version, input.Reason,
            CurrentUserId.Value, cancellationToken);
        return status switch
        {
            WriteStatus.Updated => Outcome<Guid>.Success(replacement.Id),
            WriteStatus.Conflict => Outcome<Guid>.Fail(Failure.Conflict),
            _ => Outcome<Guid>.Fail(Failure.NotFound),
        };
    }

    public async Task<Outcome<IReadOnlyList<OwnershipCorrectionDetails>>> CorrectionsAsync(Guid communityId, Guid propertyId,
        PageQuery page, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(communityId, cancellationToken) ||
            await properties.GetAsync(communityId, propertyId, cancellationToken) is null)
            return Outcome<IReadOnlyList<OwnershipCorrectionDetails>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<IReadOnlyList<OwnershipCorrectionDetails>, PageQuery>(new PageQueryValidator(), page);
        if (invalid is not null) return invalid;
        return Outcome<IReadOnlyList<OwnershipCorrectionDetails>>.Success(await ownerships.ListCorrectionsAsAdministratorAsync(
            communityId, propertyId, CurrentUserId.Value, page, cancellationToken));
    }

}
