using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class DataProtectionTests
{
    [Fact]
    public void MultipleReplicasRequireEncryptionCertificate()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("Deployment:ReplicaCount", "2"));
        Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
    }

    [PostgresFact]
    public async Task EncryptedKeyRingAndCookiesAreSharedBetweenIndependentHosts()
    {
        await using var database = await ContractDatabase.CreateAsync();
        var certificatePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pfx");
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=ComunitApp-test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
        await File.WriteAllBytesAsync(certificatePath, certificate.Export(X509ContentType.Pfx));
        try
        {
            using var first = Factory(database.ConnectionString, certificatePath);
            using var second = Factory(database.ConnectionString, certificatePath);
            const string password = "Shared-cookie!8247";
            await using (var scope = first.Services.CreateAsyncScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
                var user = new ApplicationUser { Id = Guid.NewGuid(), Email = "shared@example.test",
                    UserName = "shared@example.test", EmailConfirmed = true };
                Assert.True((await users.CreateAsync(user, password)).Succeeded);
            }
            using var client = first.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
            var csrf = await client.GetFromJsonAsync<JsonElement>("/api/session/csrf");
            using var login = new HttpRequestMessage(HttpMethod.Post, "/api/session/login")
            {
                Content = JsonContent.Create(new { email = "shared@example.test", password }),
            };
            login.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
            using var response = await client.SendAsync(login);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            var cookie = response.Headers.GetValues("Set-Cookie")
                .Single(value => value.StartsWith(".AspNetCore.Identity.Application=")).Split(';')[0];
            using var secondClient = second.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
            secondClient.DefaultRequestHeaders.Add("Cookie", cookie);
            using var shared = await secondClient.GetAsync("/api/session/communities");
            Assert.Equal(HttpStatusCode.OK, shared.StatusCode);
            await using var db = database.Context();
            var keys = await db.DataProtectionKeys.ToListAsync();
            Assert.NotEmpty(keys);
            Assert.All(keys, key => Assert.Contains("encryptedSecret", key.Xml));
            var protectedValue = first.Services.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("contract").Protect("shared-value");
            Assert.Equal("shared-value", second.Services.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("contract").Unprotect(protectedValue));
            var rotatedPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pfx");
            using var rotatedRsa = RSA.Create(2048);
            var rotatedRequest = new CertificateRequest("CN=ComunitApp-rotated", rotatedRsa,
                HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var rotatedCertificate = rotatedRequest.CreateSelfSigned(
                DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
            await File.WriteAllBytesAsync(rotatedPath, rotatedCertificate.Export(X509ContentType.Pfx));
            try
            {
                using var rotated = Factory(database.ConnectionString, rotatedPath, certificatePath);
                Assert.Equal("shared-value", rotated.Services.GetRequiredService<IDataProtectionProvider>()
                    .CreateProtector("contract").Unprotect(protectedValue));
                rotated.Services.GetRequiredService<Microsoft.AspNetCore.DataProtection.KeyManagement.IKeyManager>()
                    .CreateNewKey(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(90));
                using var restarted = Factory(database.ConnectionString, rotatedPath, certificatePath);
                Assert.Equal("shared-value", restarted.Services.GetRequiredService<IDataProtectionProvider>()
                    .CreateProtector("contract").Unprotect(protectedValue));
            }
            finally
            {
                File.Delete(rotatedPath);
            }
        }
        finally
        {
            File.Delete(certificatePath);
        }
    }

    private static WebApplicationFactory<Program> Factory(string connection, string certificate, string? previousCertificate = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Postgres", connection);
            builder.UseSetting("Deployment:ReplicaCount", "2");
            builder.UseSetting("DataProtection:CertificatePath", certificate);
            if (previousCertificate is not null)
                builder.UseSetting("DataProtection:PreviousCertificatePath", previousCertificate);
        });
}
