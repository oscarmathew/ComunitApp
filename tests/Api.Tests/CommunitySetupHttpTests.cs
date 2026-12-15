using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComunitApp.Domain.Coefficients;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class CommunitySetupHttpTests
{
    private const string Password = "Fictional-test!123";

    [PostgresFact]
    public async Task AdministratorsResumeTheWizardAndActivateOnlyWhenRequirementsAreMet()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString));
        var community = Guid.NewGuid(); var other = Guid.NewGuid(); var admin = Guid.NewGuid(); var member = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (var (id, email) in new[] { (admin, "admin@example.test"), (member, "member@example.test") })
                Assert.True((await users.CreateAsync(new ApplicationUser { Id = id, UserName = email, Email = email, EmailConfirmed = true }, Password)).Succeeded);
            var db = scope.ServiceProvider.GetRequiredService<CommunityDbContext>();
            db.Communities.AddRange(new Community(community, "A", "UTC"), new Community(other, "B", "UTC"));
            db.CommunitySetups.AddRange(new CommunitySetup(community), new CommunitySetup(other));
            db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, admin, true), MembershipFixtures.Create(db, community, member));
            await db.SaveChangesAsync();
        }
        using var client = await LoginAsync(factory, "admin@example.test");
        using var denied = await LoginAsync(factory, "member@example.test");
        var root = $"/api/communities/{community}/setup";

        var initial = await client.GetFromJsonAsync<JsonElement>(root);
        Assert.Equal("Configuring", initial.GetProperty("status").GetString());
        Assert.Equal("general", initial.GetProperty("currentStep").GetString());
        Assert.False(initial.GetProperty("canActivate").GetBoolean());
        Assert.Equal(11, initial.GetProperty("steps").GetArrayLength());
        Assert.Equal("Pending", Step(initial, "properties").GetProperty("state").GetString());
        Assert.True(Step(initial, "coefficients").GetProperty("required").GetBoolean());
        Assert.Equal("Configuring", (await client.GetFromJsonAsync<JsonElement>($"/api/communities/{community}")).GetProperty("setupStatus").GetString());

        Assert.Equal(HttpStatusCode.NotFound, (await denied.GetAsync(root)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/communities/{other}/setup")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(denied, HttpMethod.Put, root, new { version = 1, currentStep = "properties" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Put, root, new { version = 1, currentStep = "properties" }, csrf: false)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Put, root, new { version = 1, currentStep = "nowhere" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Put, root, new { version = 1, currentStep = "board", skipped = new[] { "properties" } })).StatusCode);

        var saved = await SendAsync(client, HttpMethod.Put, root, new { version = 1, currentStep = "board", skipped = new[] { "dues", "people", "dues" } });
        saved.EnsureSuccessStatusCode();
        var progress = await saved.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, progress.GetProperty("version").GetInt64());
        Assert.Equal("board", progress.GetProperty("currentStep").GetString());
        Assert.Equal(["people", "dues"], progress.GetProperty("skipped").EnumerateArray().Select(item => item.GetString()));
        Assert.Equal("Skipped", Step(progress, "dues").GetProperty("state").GetString());
        Assert.Equal("Done", Step(progress, "people").GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(client, HttpMethod.Put, root, new { version = 1, currentStep = "rules" })).StatusCode);

        var blocked = await SendAsync(client, HttpMethod.Post, root + "/activate", new { version = 2 });
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CommunityDbContext>();
            var first = new Property(community, Guid.NewGuid(), "Pis 1", PropertyKind.Residential);
            var second = new Property(community, Guid.NewGuid(), "Pis 2", PropertyKind.Residential);
            db.Properties.AddRange(first, second);
            var policy = new CoefficientPolicyRevision(community, Guid.NewGuid(), 1, CoefficientModel.Percentage, "Setup", admin, DateTimeOffset.UtcNow);
            db.CoefficientPolicyRevisions.Add(policy);
            db.PropertyCoefficientRevisions.Add(new(community, first.Id, Guid.NewGuid(), policy.Id, 1, 60, CoefficientModel.Percentage, "Initial", admin, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();

            var partial = await client.GetFromJsonAsync<JsonElement>(root);
            Assert.Equal("Done", Step(partial, "properties").GetProperty("state").GetString());
            Assert.Equal(2, Step(partial, "properties").GetProperty("count").GetInt64());
            Assert.Equal(2, Step(partial, "people").GetProperty("missing").GetInt64());
            Assert.Equal("MissingValues", Step(partial, "coefficients").GetProperty("detail").GetString());
            Assert.False(partial.GetProperty("canActivate").GetBoolean());

            db.PropertyCoefficientRevisions.Add(new(community, second.Id, Guid.NewGuid(), policy.Id, 1, 40, CoefficientModel.Percentage, "Initial", admin, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        var ready = await client.GetFromJsonAsync<JsonElement>(root);
        Assert.True(ready.GetProperty("canActivate").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(client, HttpMethod.Post, root + "/activate", new { version = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(denied, HttpMethod.Post, root + "/activate", new { version = 2 })).StatusCode);

        var activated = await SendAsync(client, HttpMethod.Post, root + "/activate", new { version = 2 });
        activated.EnsureSuccessStatusCode();
        var active = await activated.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Active", active.GetProperty("status").GetString());
        Assert.Equal("summary", active.GetProperty("currentStep").GetString());
        Assert.False(active.GetProperty("canActivate").GetBoolean());

        var repeated = await SendAsync(client, HttpMethod.Post, root + "/activate", new { version = 2 });
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        Assert.Equal(3, (await repeated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("version").GetInt64());
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(client, HttpMethod.Put, root, new { version = 3, currentStep = "rules" })).StatusCode);
        Assert.Equal("Active", (await client.GetFromJsonAsync<JsonElement>($"/api/communities/{community}")).GetProperty("setupStatus").GetString());

        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using (var audit = new NpgsqlCommand("SELECT count(*) FROM \"CommunitySetups\" WHERE \"CommunityId\"=@c AND \"ActivatedByUserId\"=@u AND \"ActivatedAt\" IS NOT NULL", connection))
        {
            audit.Parameters.AddWithValue("c", community); audit.Parameters.AddWithValue("u", admin);
            Assert.Equal(1L, await audit.ExecuteScalarAsync());
        }
        await using (var tamper = new NpgsqlCommand("UPDATE \"CommunitySetups\" SET \"CurrentStep\"='general' WHERE \"CommunityId\"=@c", connection))
        {
            tamper.Parameters.AddWithValue("c", community);
            await Assert.ThrowsAsync<PostgresException>(() => tamper.ExecuteNonQueryAsync());
        }
    }

    [PostgresFact]
    public async Task GlobalAdministratorsCreateCommunitiesThatStartInTheWizard()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString));
        var admin = Guid.NewGuid();
        var legacy = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            if (!await roles.RoleExistsAsync("GlobalAdministrator")) Assert.True((await roles.CreateAsync(new IdentityRole<Guid>("GlobalAdministrator"))).Succeeded);
            var user = new ApplicationUser { Id = admin, UserName = "global@example.test", Email = "global@example.test", EmailConfirmed = true };
            Assert.True((await users.CreateAsync(user, Password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, "GlobalAdministrator")).Succeeded);
            var db = scope.ServiceProvider.GetRequiredService<CommunityDbContext>();
            db.Communities.Add(new Community(legacy, "Legacy", "UTC"));
            await db.SaveChangesAsync();
        }
        using var client = await LoginAsync(factory, "global@example.test");

        var created = await SendAsync(client, HttpMethod.Post, "/api/communities", new { name = "Nova", timeZoneId = "Europe/Madrid" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = await created.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Configuring", body.GetProperty("setupStatus").GetString());
        var id = body.GetProperty("id").GetGuid();

        var list = await client.GetFromJsonAsync<JsonElement>("/api/session/communities");
        Assert.Equal("Configuring", list.EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == id).GetProperty("setupStatus").GetString());
        Assert.Equal("Active", list.EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == legacy).GetProperty("setupStatus").GetString());
        Assert.Equal("general", (await client.GetFromJsonAsync<JsonElement>($"/api/communities/{id}/setup")).GetProperty("currentStep").GetString());
    }

    private static JsonElement Step(JsonElement setup, string id) =>
        setup.GetProperty("steps").EnumerateArray().Single(step => step.GetProperty("id").GetString() == id);

    private static async Task<HttpClient> LoginAsync(WebApplicationFactory<Program> factory, string email)
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var login = await SendAsync(client, HttpMethod.Post, "/api/session/login", new { email, password = Password });
        login.EnsureSuccessStatusCode();
        return client;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string url, object body, bool csrf = true)
    {
        using var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body) };
        if (csrf)
        {
            var data = await client.GetFromJsonAsync<JsonElement>("/api/session/csrf");
            request.Headers.Add("X-CSRF-TOKEN", data.GetProperty("token").GetString());
        }
        return await client.SendAsync(request);
    }
}
