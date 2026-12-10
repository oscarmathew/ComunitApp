using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.People;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
namespace ComunitApp.Api.Tests;

public sealed class CommunityIsolationHttpTests
{
    [PostgresFact]
    public async Task AdministratorOfOneCommunityCannotReachPeopleOrOwnershipsOfAnother()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString));
        var own = Guid.NewGuid(); var foreign = Guid.NewGuid(); var admin = Guid.NewGuid();
        var ownPerson = Guid.NewGuid(); var ownProperty = Guid.NewGuid(); var foreignPerson = Guid.NewGuid(); var foreignProperty = Guid.NewGuid();
        const string password = "Valid-test!123"; const string email = "isolated@example.test";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.CreateAsync(new ApplicationUser { Id = admin, UserName = email, Email = email, EmailConfirmed = true }, password)).Succeeded);
            var db = scope.ServiceProvider.GetRequiredService<CommunityDbContext>();
            db.Communities.AddRange(new Community(own, "A", "UTC"), new Community(foreign, "B", "UTC"));
            db.CommunityMemberships.Add(MembershipFixtures.Create(db, own, admin, true));
            db.People.AddRange(new Person(own, ownPerson, "Own person", null), new Person(foreign, foreignPerson, "Foreign person", null));
            db.Properties.AddRange(new Property(own, ownProperty, "Own home", PropertyKind.Residential), new Property(foreign, foreignProperty, "Foreign home", PropertyKind.Residential));
            await db.SaveChangesAsync();
        }
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        await Login(client, email, password);
        var ownRoot = $"/api/communities/{own}"; var foreignRoot = $"/api/communities/{foreign}";
        (await client.GetAsync(ownRoot + "/people")).EnsureSuccessStatusCode();

        // Foreign community routes.
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(foreignRoot + "/people")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(foreignRoot + "/properties")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(foreignRoot + $"/properties/{foreignProperty}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, foreignRoot + "/properties", new { name = "Intruder home", kind = "Residential" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, foreignRoot + $"/properties/{foreignProperty}", new { name = "Renamed home", kind = "Residential", version = 1 }, HttpMethod.Put)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, foreignRoot + $"/properties/{foreignProperty}/restore", new { version = 1, reason = "Cross-community restore" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(foreignRoot + $"/people/{foreignPerson}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(foreignRoot + $"/people/{foreignPerson}/ownerships")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, foreignRoot + "/people", new { name = "Intruder", email = (string?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, foreignRoot + $"/people/{foreignPerson}", new { name = "Renamed", email = (string?)null, version = 1 }, HttpMethod.Put)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, foreignRoot + $"/people/{foreignPerson}/archive", new { version = 1, reason = "Cross-community archive" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, foreignRoot + $"/properties/{foreignProperty}/archive", new { version = 1, reason = "Cross-community archive" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(foreignRoot + $"/properties/{foreignProperty}/ownerships")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(foreignRoot + $"/properties/{foreignProperty}/ownerships/corrections")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, foreignRoot + $"/properties/{foreignProperty}/ownerships", new { personId = foreignPerson, validFrom = "2026-01-01" })).StatusCode);

        // Foreign IDs smuggled through the caller own community.
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(ownRoot + $"/people/{foreignPerson}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(ownRoot + $"/properties/{foreignProperty}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(ownRoot + $"/properties/{foreignProperty}/ownerships")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, ownRoot + $"/properties/{ownProperty}/ownerships", new { personId = foreignPerson, validFrom = "2026-01-01" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, ownRoot + $"/properties/{foreignProperty}/ownerships", new { personId = ownPerson, validFrom = "2026-01-01" })).StatusCode);

        await using var verify = fixture.Context();
        Assert.Equal("Foreign person", verify.People.Single(p => p.Id == foreignPerson).Name);
        Assert.Empty(verify.Ownerships);
        Assert.Empty(verify.ArchiveAudits);
        Assert.Equal("Foreign home", verify.Properties.Single(p => p.Id == foreignProperty).Name);
        Assert.False(verify.People.Single(p => p.Id == foreignPerson).IsArchived);
        Assert.False(verify.Properties.Single(p => p.Id == foreignProperty).IsArchived);
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, string path, object body, HttpMethod? method = null)
    {
        var token = await client.GetFromJsonAsync<JsonElement>("/api/session/csrf"); using var request = new HttpRequestMessage(method ?? HttpMethod.Post, path) { Content = JsonContent.Create(body) }; request.Headers.Add("X-CSRF-TOKEN", token.GetProperty("token").GetString()); return await client.SendAsync(request);
    }
    private static async Task Login(HttpClient client, string email, string password) => (await Send(client, "/api/session/login", new { email, password })).EnsureSuccessStatusCode();
}
