using ComunitApp.Application.Common;
using FluentValidation;

namespace ComunitApp.Application.Identity;

public sealed record EmailMessage(string To, string Subject, string TextBody);
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

public sealed record PasswordResetResult(bool Succeeded, bool InvalidToken, string[] Errors);
public interface IPasswordResetAccounts
{
    Task<string?> CreateTokenAsync(string email, CancellationToken cancellationToken);
    Task<PasswordResetResult> ResetAsync(string email, string token, string password, CancellationToken cancellationToken);
}

public interface IPasswordResetLinks
{
    string Create(string email, string token);
}

public sealed record PasswordResetRequestInput(string? Email);
public sealed class PasswordResetRequestInputValidator : AbstractValidator<PasswordResetRequestInput>
{
    public PasswordResetRequestInputValidator() => RuleFor(input => input.Email).Cascade(CascadeMode.Stop)
        .NotEmpty().WithErrorCode("passwordReset.email.invalid")
        .MaximumLength(256).WithErrorCode("passwordReset.email.invalid")
        .EmailAddress().WithErrorCode("passwordReset.email.invalid");
}

public sealed record PasswordResetInput(string? Email, string? Token, string? Password);
public sealed class PasswordResetInputValidator : AbstractValidator<PasswordResetInput>
{
    public PasswordResetInputValidator()
    {
        RuleFor(input => input.Email).Cascade(CascadeMode.Stop).NotEmpty().WithErrorCode("passwordReset.email.invalid")
            .MaximumLength(256).WithErrorCode("passwordReset.email.invalid");
        RuleFor(input => input.Token).Cascade(CascadeMode.Stop).NotEmpty().WithErrorCode("passwordReset.token.invalid")
            .MaximumLength(2048).WithErrorCode("passwordReset.token.invalid");
        RuleFor(input => input.Password).Cascade(CascadeMode.Stop).NotEmpty().WithErrorCode("passwordReset.password.invalid")
            .MaximumLength(1024).WithErrorCode("passwordReset.password.invalid");
    }
}

public sealed class PasswordRecoveryService(IPasswordResetAccounts accounts, IPasswordResetLinks links, IEmailSender email)
{
    // The response never reveals whether the address belongs to an account.
    public async Task<Outcome<bool>> RequestAsync(string? address, CancellationToken cancellationToken)
    {
        var invalid = Validation.Check<bool, PasswordResetRequestInput>(new PasswordResetRequestInputValidator(), new(address));
        if (invalid is not null) return invalid;
        var normalized = address!.Trim();
        var token = await accounts.CreateTokenAsync(normalized, cancellationToken);
        if (token is null) return Outcome<bool>.Success(true);
        var link = links.Create(normalized, token);
        await email.SendAsync(new(normalized, "ComunitAPP · Restabliment de contrasenya",
            "Hem rebut una sol·licitud per restablir la contrasenya del teu compte de ComunitAPP.\n\n" +
            $"Obre aquest enllaç durant la propera hora per triar-ne una de nova:\n{link}\n\n" +
            "Si no has fet aquesta sol·licitud, pots ignorar aquest missatge. La contrasenya actual no canviarà."),
            cancellationToken);
        return Outcome<bool>.Success(true);
    }

    public async Task<Outcome<bool>> ResetAsync(string? address, string? token, string? password, CancellationToken cancellationToken)
    {
        var invalid = Validation.Check<bool, PasswordResetInput>(new PasswordResetInputValidator(), new(address, token, password));
        if (invalid is not null) return invalid;
        var result = await accounts.ResetAsync(address!.Trim(), token!, password!, cancellationToken);
        if (result.Succeeded) return Outcome<bool>.Success(true);
        return result.InvalidToken
            ? Outcome<bool>.Invalid("token", "passwordReset.token.invalid")
            : Outcome<bool>.Invalid("password", result.Errors);
    }
}
