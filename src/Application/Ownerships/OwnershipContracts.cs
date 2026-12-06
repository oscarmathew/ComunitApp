using ComunitApp.Application.Common;
using ComunitApp.Domain.Ownerships;
using FluentValidation;

namespace ComunitApp.Application.Ownerships;

public sealed record OwnershipDetails(Guid Id, Guid PropertyId, Guid PersonId, string PersonName,
    DateOnly ValidFrom, DateOnly? ValidTo, long Version, Guid CreatedByUserId, DateTimeOffset CreatedAt,
    Guid? EndedByUserId, DateTimeOffset? EndedAt, bool IsSuperseded = false);
public sealed record OwnershipInput(Guid PersonId, DateOnly ValidFrom, DateOnly? ValidTo = null);
public sealed record EndOwnershipInput(DateOnly ValidTo, long Version = 1);

public sealed class OwnershipInputValidator : AbstractValidator<OwnershipInput>
{
    public OwnershipInputValidator()
    {
        RuleFor(input => input.PersonId).NotEmpty().WithErrorCode("ownership.person.invalid");
        RuleFor(input => input.ValidFrom).Must(Ownership.ValidStart).WithErrorCode("ownership.start.invalid");
        RuleFor(input => input.ValidTo).Must((input, end) => !end.HasValue || Ownership.ValidEnd(input.ValidFrom, end.Value))
            .WithErrorCode("ownership.end.invalid");
    }
}

public sealed class EndOwnershipInputValidator : AbstractValidator<EndOwnershipInput>
{
    public EndOwnershipInputValidator()
    {
        RuleFor(input => input.ValidTo).Must(Ownership.ValidStart).WithErrorCode("ownership.end.invalid");
        RuleFor(input => input.Version).InclusiveBetween(1, long.MaxValue - 1).WithErrorCode("version.invalid");
    }
}

public sealed record CorrectOwnershipInput(Guid PersonId, DateOnly ValidFrom, DateOnly? ValidTo, string Reason, long Version);
public sealed record OwnershipCorrectionDetails(Guid Id, Guid OriginalOwnershipId, Guid ReplacementOwnershipId,
    string OriginalPersonName, DateOnly OriginalValidFrom, DateOnly? OriginalValidTo,
    string ReplacementPersonName, DateOnly ReplacementValidFrom, DateOnly? ReplacementValidTo,
    string Reason, Guid CorrectedByUserId, string? CorrectedByName, DateTimeOffset CorrectedAt);

public sealed class CorrectOwnershipInputValidator : AbstractValidator<CorrectOwnershipInput>
{
    public CorrectOwnershipInputValidator()
    {
        RuleFor(input => input.PersonId).NotEmpty().WithErrorCode("ownership.person.invalid");
        RuleFor(input => input.ValidFrom).Must(Ownership.ValidStart).WithErrorCode("ownership.start.invalid");
        RuleFor(input => input.ValidTo).Must((input, end) => !end.HasValue || Ownership.ValidEnd(input.ValidFrom, end.Value))
            .WithErrorCode("ownership.end.invalid");
        RuleFor(input => input.Reason).Must(OwnershipCorrection.ValidReason).WithErrorCode("ownership.correction.reason.invalid");
        RuleFor(input => input.Version).InclusiveBetween(1, long.MaxValue - 1).WithErrorCode("version.invalid");
    }
}

public interface IOwnershipRepository
{
    Task<WriteStatus> CorrectAsAdministratorAsync(Ownership replacement, Guid originalOwnershipId, long originalVersion,
        string reason, Guid userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<OwnershipCorrectionDetails>> ListCorrectionsAsAdministratorAsync(Guid communityId, Guid propertyId,
        Guid userId, PageQuery page, CancellationToken cancellationToken);
    Task<IReadOnlyList<OwnershipDetails>> ListAsAdministratorAsync(Guid communityId, Guid propertyId,
        Guid userId, PageQuery page, CancellationToken cancellationToken);
    Task<OwnershipDetails?> GetAsAdministratorAsync(Guid communityId, Guid propertyId, Guid ownershipId,
        Guid userId, CancellationToken cancellationToken);
    Task<WriteStatus> AddAsAdministratorAsync(Ownership ownership, Guid userId, CancellationToken cancellationToken);
    Task<WriteStatus> EndAsAdministratorAsync(Guid communityId, Guid propertyId, Guid ownershipId,
        Guid userId, EndOwnershipInput input, DateTimeOffset endedAt, CancellationToken cancellationToken);
}
