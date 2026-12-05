using FluentValidation;

namespace ComunitApp.Application.Identity;

public sealed record LoginInput(string Email, string Password);
public sealed class LoginInputValidator : AbstractValidator<LoginInput>
{
    public LoginInputValidator()
    {
        RuleFor(input => input.Email).Cascade(CascadeMode.Stop).NotEmpty().WithErrorCode("login.email.invalid").MaximumLength(256).WithErrorCode("login.email.invalid");
        RuleFor(input => input.Password).Cascade(CascadeMode.Stop).NotEmpty().WithErrorCode("login.password.invalid").MaximumLength(1024).WithErrorCode("login.password.invalid");
    }
}
