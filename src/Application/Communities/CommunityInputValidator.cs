using ComunitApp.Domain.Communities;
using FluentValidation;

namespace ComunitApp.Application.Communities;

public sealed class CommunityInputValidator : AbstractValidator<CommunityInput>
{
    public CommunityInputValidator()
    {
        RuleFor(input => input.Name).Must(Community.ValidName).WithErrorCode("community.name.invalid");
        RuleFor(input => input.TimeZoneId).Must(Community.ValidTimeZone).WithErrorCode("community.timeZone.invalid");
        RuleFor(input => input.Version).InclusiveBetween(1, long.MaxValue - 1).WithErrorCode("version.invalid");
    }
}
