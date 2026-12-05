using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ComunitApp.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class DataProtectionConfigurationTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ReplicaCountMustBePositive(int replicas)
    {
        var config = Configuration(new() { ["Deployment:ReplicaCount"] = replicas.ToString() });
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddSharedDataProtection(config));
    }

    [Fact]
    public void RotationRequiresCurrentCertificate()
    {
        var config = Configuration(new() { ["DataProtection:PreviousCertificatePath"] = "previous.pfx" });
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddSharedDataProtection(config));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CertificatesMustContainPrivateKeys(bool previous)
    {
        var currentPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pfx");
        var previousPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pfx");
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=configuration-test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
        using var publicCertificate = X509CertificateLoader.LoadCertificate(certificate.Export(X509ContentType.Cert));
        File.WriteAllBytes(currentPath, (previous ? certificate : publicCertificate).Export(X509ContentType.Pfx));
        File.WriteAllBytes(previousPath, publicCertificate.Export(X509ContentType.Pfx));
        try
        {
            var values = new Dictionary<string, string?> { ["DataProtection:CertificatePath"] = currentPath };
            if (previous) values["DataProtection:PreviousCertificatePath"] = previousPath;
            Assert.Throws<InvalidOperationException>(() =>
                new ServiceCollection().AddSharedDataProtection(Configuration(values)));
        }
        finally
        {
            File.Delete(currentPath);
            File.Delete(previousPath);
        }
    }

    private static IConfiguration Configuration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();
}
