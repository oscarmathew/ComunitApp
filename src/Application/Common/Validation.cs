using FluentValidation;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Application.Common;

public sealed record EmailInput(string? Email);
public sealed class EmailInputValidator : AbstractValidator<EmailInput>
{
    public EmailInputValidator() => RuleFor(input => input.Email)
        .Must(CommunityInvitation.ValidEmail).WithErrorCode("invitation.email.invalid");
}

public static class Validation
{
    public static Outcome<T>? Check<T, TInput>(IValidator<TInput> validator, TInput input)
    {
        var result = validator.Validate(input);
        if (result.IsValid) return null;
        return new(default, Failure.Invalid,
            result.Errors.GroupBy(error => error.PropertyName)
                .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorCode).Distinct().ToArray()));
    }
}
