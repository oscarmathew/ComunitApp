using System.Net;
using ComunitApp.Api;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class TrustedReverseProxyTests
{
    [Theory]
    [InlineData(null, "192.0.2.10", "http", "192.0.2.10")]
    [InlineData("192.0.2.10", "192.0.2.10", "https", "198.51.100.7")]
    [InlineData("192.0.2.10", "::ffff:192.0.2.10", "https", "198.51.100.7")]
    [InlineData("192.0.2.10", "192.0.2.11", "http", "192.0.2.11")]
    public async Task OnlyConfiguredPeerCanForwardClientAndScheme(string? proxy, string peer,
        string expectedScheme, string expectedClient)
    {
        var values = new Dictionary<string, string?>();
        if (proxy is not null) values["ReverseProxy:KnownProxies:0"] = proxy;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddTrustedReverseProxy(configuration);
        using var provider = services.BuildServiceProvider();
        var pipeline = new ApplicationBuilder(provider);
        pipeline.UseTrustedReverseProxy();
        pipeline.Run(_ => Task.CompletedTask);
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
        context.Request.Scheme = "http";
        context.Request.Host = new HostString("localhost");
        // A client-supplied prefix must not override the single peer-supplied hop.
        context.Request.Headers["X-Forwarded-For"] = "203.0.113.99, 198.51.100.7";
        context.Request.Headers["X-Forwarded-Proto"] = "http, https";
        context.Request.Headers["X-Forwarded-Host"] = "attacker.invalid";

        await pipeline.Build()(context);

        Assert.Equal(expectedScheme, context.Request.Scheme);
        Assert.Equal(IPAddress.Parse(expectedClient), context.Connection.RemoteIpAddress);
        Assert.Equal("localhost", context.Request.Host.Host);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    [InlineData("proxy.example")]
    public void InvalidOrUnspecifiedProxyStopsStartup(string proxy)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ReverseProxy:KnownProxies:0"] = proxy,
        }).Build();
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddTrustedReverseProxy(configuration));
    }
}
