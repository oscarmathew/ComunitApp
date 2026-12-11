using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using ComunitApp.Application.Identity;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class PasswordRecoveryTests
{
    [Fact]
    public async Task RequestForUnknownAccountSendsNothingAndSucceeds()
    {
        var mail = new CapturingEmailSender();
        var service = new PasswordRecoveryService(new FakeAccounts(null), new FakeLinks(), mail);

        var outcome = await service.RequestAsync("unknown@example.test", CancellationToken.None);

        Assert.Null(outcome.Error);
        Assert.Empty(mail.Messages);
    }

    [Fact]
    public async Task RequestForKnownAccountSendsLink()
    {
        var mail = new CapturingEmailSender();
        var service = new PasswordRecoveryService(new FakeAccounts("token"), new FakeLinks(), mail);

        var outcome = await service.RequestAsync(" person@example.test ", CancellationToken.None);

        Assert.Null(outcome.Error);
        var message = Assert.Single(mail.Messages);
        Assert.Equal("person@example.test", message.To);
        Assert.Contains("https://app.test/reset/token", message.TextBody);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-email")]
    public async Task RequestRejectsInvalidEmail(string? email)
    {
        var service = new PasswordRecoveryService(new FakeAccounts("token"), new FakeLinks(), new CapturingEmailSender());

        var outcome = await service.RequestAsync(email, CancellationToken.None);

        Assert.Equal(Application.Common.Failure.Invalid, outcome.Error);
    }

    [PostgresFact]
    public async Task ResetFlowChangesPasswordOnceAndDoesNotRevealAccounts()
    {
        const string oldPassword = "Test-password!428";
        const string newPassword = "Other-password!913";
        var mail = new CapturingEmailSender();
        var connectionString = Environment.GetEnvironmentVariable(PostgresSessionTests.ConnectionVariable)!;
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Postgres", connectionString);
            builder.UseSetting("Email:PublicBaseUrl", "https://app.test");
            builder.ConfigureTestServices(services => services.AddSingleton<IEmailSender>(mail));
        });

        var email = $"{Guid.NewGuid():N}@example.test";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<CommunityDbContext>().Database.MigrateAsync();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = email, Email = email, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(user, oldPassword)).Succeeded);
        }

        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

        using var unknown = await SendWithCsrfAsync(client, "/api/session/password-reset/request",
            new { email = $"{Guid.NewGuid():N}@example.test" });
        Assert.Equal(HttpStatusCode.NoContent, unknown.StatusCode);
        Assert.Empty(mail.Messages);

        using var withoutCsrf = await client.PostAsJsonAsync("/api/session/password-reset/request", new { email });
        Assert.Equal(HttpStatusCode.BadRequest, withoutCsrf.StatusCode);
        Assert.Empty(mail.Messages);

        using var known = await SendWithCsrfAsync(client, "/api/session/password-reset/request", new { email });
        Assert.Equal(HttpStatusCode.NoContent, known.StatusCode);
        var message = Assert.Single(mail.Messages);
        Assert.Equal(email, message.To);
        var match = Regex.Match(message.TextBody, @"https://app\.test/\?password-reset=([^&\s]+)&email=(\S+)");
        Assert.True(match.Success);
        var token = Uri.UnescapeDataString(match.Groups[1].Value);
        Assert.Equal(email, Uri.UnescapeDataString(match.Groups[2].Value));

        using var wrongToken = await SendWithCsrfAsync(client, "/api/session/password-reset/confirm",
            new { email, token = "invalid", password = newPassword });
        Assert.Equal(HttpStatusCode.BadRequest, wrongToken.StatusCode);
        var wrongTokenBody = await wrongToken.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("passwordReset.token.invalid", wrongTokenBody.GetProperty("errors").GetProperty("token")[0].GetString());

        using var weakPassword = await SendWithCsrfAsync(client, "/api/session/password-reset/confirm",
            new { email, token, password = "weak" });
        Assert.Equal(HttpStatusCode.BadRequest, weakPassword.StatusCode);

        using var reset = await SendWithCsrfAsync(client, "/api/session/password-reset/confirm",
            new { email, token, password = newPassword });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        using var reused = await SendWithCsrfAsync(client, "/api/session/password-reset/confirm",
            new { email, token, password = oldPassword });
        Assert.Equal(HttpStatusCode.BadRequest, reused.StatusCode);

        using var login = await SendWithCsrfAsync(client, "/api/session/login", new { email, password = newPassword });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
    }

    private static async Task<HttpResponseMessage> SendWithCsrfAsync(HttpClient client, string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/session/csrf");
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        return await client.SendAsync(request);
    }

    private sealed class CapturingEmailSender : IEmailSender
    {
        public List<EmailMessage> Messages { get; } = [];

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            lock (Messages) Messages.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeAccounts(string? token) : IPasswordResetAccounts
    {
        public Task<string?> CreateTokenAsync(string email, CancellationToken cancellationToken) => Task.FromResult(token);

        public Task<PasswordResetResult> ResetAsync(string email, string token, string password, CancellationToken cancellationToken) =>
            Task.FromResult(new PasswordResetResult(true, false, []));
    }

    private sealed class FakeLinks : IPasswordResetLinks
    {
        public string Create(string email, string token) => "https://app.test/reset/" + token;
    }
}
