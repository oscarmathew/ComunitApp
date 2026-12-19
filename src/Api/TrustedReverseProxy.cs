using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace ComunitApp.Api;

public static class TrustedReverseProxy
{
    private sealed record ProxyConfiguration(bool Enabled);

    public static void AddTrustedReverseProxy(this IServiceCollection services, IConfiguration configuration)
    {
        var addresses = configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [];
        var proxies = addresses.Select(address => IPAddress.TryParse(address, out var ip) ? ip :
            throw new InvalidOperationException("ReverseProxy:KnownProxies must contain IP addresses.")).ToArray();
        if (proxies.Any(ip => ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)))
            throw new InvalidOperationException("ReverseProxy:KnownProxies cannot contain unspecified addresses.");

        services.AddSingleton(new ProxyConfiguration(proxies.Length > 0));
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            foreach (var ip in proxies) options.KnownProxies.Add(ip);
        });
    }

    public static void UseTrustedReverseProxy(this IApplicationBuilder app)
    {
        // Empty ASP.NET Core proxy lists mean trust all. Do not enable the middleware in that case.
        if (app.ApplicationServices.GetRequiredService<ProxyConfiguration>().Enabled)
            app.UseForwardedHeaders();
    }
}
