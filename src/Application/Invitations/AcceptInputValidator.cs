using FluentValidation;

namespace ComunitApp.Application.Invitations;

public sealed record AcceptInput(string? Token);
public sealed class AcceptInputValidator : AbstractValidator<AcceptInput>
{
    public AcceptInputValidator() => RuleFor(input => input.Token).Cascade(CascadeMode.Stop).NotEmpty().WithErrorCode("invitation.token.invalid")
        .Matches("^[a-fA-F0-9]{64}$").WithErrorCode("invitation.token.invalid");
}
