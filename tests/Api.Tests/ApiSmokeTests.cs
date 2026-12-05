using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class ApiSmokeTests
{
    [Theory]
    [InlineData("Development", HttpStatusCode.OK)]
    [InlineData("Production", HttpStatusCode.NotFound)]
    public async Task OpenApiIsOnlyAvailableInDevelopment(string environment, HttpStatusCode expected)
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseSetting("environment", environment));
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/session/communities")]
    [InlineData("/api/communities/00000000-0000-0000-0000-000000000001/properties/00000000-0000-0000-0000-000000000002/ownerships")]
    public async Task CommunityDataRequiresAuthentication(string path)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient(new() { AllowAutoRedirect = false });
        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task LoginRequiresCsrfTokenBeforeAccessingDatabase()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var request = new StringContent(
            """{"email":"demo@example.test","password":"example"}""", System.Text.Encoding.UTF8, "application/json");
        using var response = await client.PostAsync("/api/session/login", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task LivenessAndProblemDetailsAreAvailableWithoutDatabase()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        using var health = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);

        using var missing = await client.GetAsync("/missing");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("application/problem+json", missing.Content.Headers.ContentType?.MediaType);
    }
}
