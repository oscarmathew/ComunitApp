using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class SecretFileConfigurationTests
{
    [Fact]
    public void SecretFilesUseHierarchicalKeysAndOverridePlainSettings()
    {
        var path = Path.Combine(Path.GetTempPath(), "comunitapp-secrets-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try
        {
            File.WriteAllText(Path.Combine(path, "ConnectionStrings__Postgres"), "Host=secret-test.invalid;Database=fictitious");
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
                .UseSetting("Secrets:Directory", path)
                .UseSetting("ConnectionStrings:Postgres", "Host=plain-test.invalid"));
            var configuration = factory.Services.GetRequiredService<IConfiguration>();
            Assert.Equal("Host=secret-test.invalid;Database=fictitious", configuration.GetConnectionString("Postgres"));
        }
        finally { Directory.Delete(path, recursive: true); }
    }

    [Fact]
    public void ExplicitMissingSecretDirectoryStopsStartup()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("Secrets:Directory", Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));
        Assert.Throws<DirectoryNotFoundException>(() => factory.Services);
    }
}
