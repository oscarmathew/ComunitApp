using ComunitApp.Domain.Communities;
using FluentValidation;

namespace ComunitApp.Application.Properties;

public sealed class PropertyInputValidator : AbstractValidator<PropertyInput>
{
    public PropertyInputValidator()
    {
        RuleFor(input => input.Name).Must(Property.ValidName).WithErrorCode("property.name.invalid");
        RuleFor(input => input.Kind).Must(Property.ValidKind).WithErrorCode("property.kind.invalid");
        RuleFor(input => input.Version).InclusiveBetween(1, long.MaxValue - 1).WithErrorCode("version.invalid");
    }
}
