using System.Net;
using System.Net.Mail;
using System.Text;
using ComunitApp.Application.Identity;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ComunitApp.Infrastructure.Services;

public sealed class EmailOptions
{
    public string? Host { get; set; }
    public int Port { get; set; } = 25;
    public bool EnableSsl { get; set; }
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public string FromAddress { get; set; } = "no-reply@comunitapp.local";
    public string FromName { get; set; } = "ComunitAPP";
    public string PublicBaseUrl { get; set; } = "https://localhost:4200";
}

public static class EmailDeliveryConfiguration
{
    public static IServiceCollection AddEmailDelivery(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<EmailOptions>().Bind(configuration.GetSection("Email"))
            .Validate(options => Uri.TryCreate(options.PublicBaseUrl, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp), "Email:PublicBaseUrl must be an absolute URL.")
            .Validate(options => string.IsNullOrWhiteSpace(options.Host) || options.Port is > 0 and <= 65535, "Email:Port is invalid.")
            .Validate(options => MailAddress.TryCreate(options.FromAddress, out _), "Email:FromAddress is invalid.")
            .ValidateOnStart();
        services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromHours(1));
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddSingleton<IPasswordResetLinks, PasswordResetLinks>();
        services.AddScoped<IPasswordResetAccounts, PasswordResetAccounts>();
        return services;
    }
}

public sealed class SmtpEmailSender(IOptions<EmailOptions> options, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    // Delivery failures are logged without recipients or content and never surface to the caller.
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.Host))
        {
            logger.LogWarning("Email delivery is not configured; message discarded.");
            return;
        }

        using var mail = new MailMessage(new MailAddress(settings.FromAddress, settings.FromName), new MailAddress(message.To))
        {
            Subject = message.Subject,
            Body = message.TextBody,
            IsBodyHtml = false,
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8,
        };
        using var client = new SmtpClient(settings.Host, settings.Port) { EnableSsl = settings.EnableSsl };
        if (!string.IsNullOrEmpty(settings.UserName))
            client.Credentials = new NetworkCredential(settings.UserName, settings.Password);
        try
        {
            await client.SendMailAsync(mail, cancellationToken);
        }
        catch (Exception exception) when (exception is SmtpException or InvalidOperationException)
        {
            logger.LogError("Email delivery failed: {ErrorType}.", exception.GetType().Name);
        }
    }
}

public sealed class PasswordResetLinks(IOptions<EmailOptions> options) : IPasswordResetLinks
{
    public string Create(string email, string token) =>
        $"{options.Value.PublicBaseUrl.TrimEnd('/')}/?password-reset={Uri.EscapeDataString(token)}&email={Uri.EscapeDataString(email)}";
}

public sealed class PasswordResetAccounts(UserManager<ApplicationUser> users, ILogger<PasswordResetAccounts> logger) : IPasswordResetAccounts
{
    public async Task<string?> CreateTokenAsync(string email, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await users.FindByEmailAsync(email);
        if (user is null || !user.EmailConfirmed) return null;
        var token = await users.GeneratePasswordResetTokenAsync(user);
        logger.LogInformation("Password reset requested for account {UserId}.", user.Id);
        return WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
    }

    public async Task<PasswordResetResult> ResetAsync(string email, string token, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await users.FindByEmailAsync(email);
        if (user is null || !user.EmailConfirmed) return new(false, true, []);
        string decoded;
        try
        {
            decoded = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
        }
        catch (FormatException)
        {
            return new(false, true, []);
        }

        var result = await users.ResetPasswordAsync(user, decoded, password);
        if (result.Succeeded)
        {
            logger.LogInformation("Password reset completed for account {UserId}.", user.Id);
            return new(true, false, []);
        }

        return result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.InvalidToken))
            ? new(false, true, [])
            : new(false, false, result.Errors.Select(error => "identity." + error.Code).ToArray());
    }
}
