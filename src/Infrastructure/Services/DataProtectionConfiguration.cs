using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ComunitApp.Infrastructure.Services;

public static class DataProtectionConfiguration
{
    public static void AddSharedDataProtection(this IServiceCollection services, IConfiguration configuration)
    {
        var replicas = configuration.GetValue("Deployment:ReplicaCount", 1);
        var path = configuration["DataProtection:CertificatePath"];
        if (replicas > 1 && string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException("Multiple replicas require a Data Protection encryption certificate.");
        var builder = services.AddDataProtection().SetApplicationName("ComunitApp")
            .PersistKeysToDbContext<CommunityDbContext>();
        if (!string.IsNullOrWhiteSpace(path))
        {
            var certificate = X509CertificateLoader.LoadPkcs12FromFile(path, configuration["DataProtection:CertificatePassword"]);
            builder.ProtectKeysWithCertificate(certificate);
            var previous = configuration["DataProtection:PreviousCertificatePath"];
            if (!string.IsNullOrWhiteSpace(previous))
            {
                var oldCertificate = X509CertificateLoader.LoadPkcs12FromFile(previous,
                    configuration["DataProtection:PreviousCertificatePassword"]);
                builder.UnprotectKeysWithAnyCertificate(certificate, oldCertificate);
            }
        }
    }
}
