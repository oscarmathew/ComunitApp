using ComunitApp.Domain.Communities;
using FluentValidation;

namespace ComunitApp.Application.Common;

public enum ArchiveStatus { NotFound, Updated, Conflict, InUse }

public sealed record ArchiveInput(long Version, string Reason);

public sealed class ArchiveInputValidator : AbstractValidator<ArchiveInput>
{
    public ArchiveInputValidator()
    {
        RuleFor(input => input.Version).InclusiveBetween(1, long.MaxValue - 1).WithErrorCode("version.invalid");
        RuleFor(input => input.Reason).Must(ArchiveAudit.ValidReason).WithErrorCode("archive.reason.invalid");
    }
}

public static class ArchiveOutcome
{
    public static Outcome<bool> From(ArchiveStatus status, string inUseCode) => status switch
    {
        ArchiveStatus.Updated => Outcome<bool>.Success(true),
        ArchiveStatus.Conflict => Outcome<bool>.Fail(Failure.Conflict),
        ArchiveStatus.InUse => Outcome<bool>.Invalid("archive", inUseCode),
        _ => Outcome<bool>.Fail(Failure.NotFound),
    };
}
