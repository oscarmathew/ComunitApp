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
        if (replicas < 1)
            throw new InvalidOperationException("Deployment:ReplicaCount must be at least one.");
        var path = configuration["DataProtection:CertificatePath"];
        var previous = configuration["DataProtection:PreviousCertificatePath"];
        if (!string.IsNullOrWhiteSpace(previous) && string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException("Certificate rotation requires a current certificate.");
        if (replicas > 1 && string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException("Multiple replicas require a Data Protection encryption certificate.");
        var builder = services.AddDataProtection().SetApplicationName("ComunitApp")
            .PersistKeysToDbContext<CommunityDbContext>();
        if (!string.IsNullOrWhiteSpace(path))
        {
            var certificate = X509CertificateLoader.LoadPkcs12FromFile(path, configuration["DataProtection:CertificatePassword"]);
            if (!certificate.HasPrivateKey)
            {
                certificate.Dispose();
                throw new InvalidOperationException("The Data Protection certificate requires a private key.");
            }
            builder.ProtectKeysWithCertificate(certificate);
            if (!string.IsNullOrWhiteSpace(previous))
            {
                var oldCertificate = X509CertificateLoader.LoadPkcs12FromFile(previous,
                    configuration["DataProtection:PreviousCertificatePassword"]);
                if (!oldCertificate.HasPrivateKey)
                {
                    oldCertificate.Dispose();
                    certificate.Dispose();
                    throw new InvalidOperationException("The previous Data Protection certificate requires a private key.");
                }
                builder.UnprotectKeysWithAnyCertificate(certificate, oldCertificate);
            }
        }
    }
}
