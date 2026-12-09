using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.People;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
namespace ComunitApp.Api.Tests;

public sealed class CommunityUsersHttpTests
{
    [PostgresFact]
    public async Task PersonBoundInvitationsManagementAndRevocationStayLocalAndNeverInferLinksFromEmail()
    {
        await using var fixture = await ContractDatabase.CreateAsync(); using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString));
        var community = Guid.NewGuid(); var other = Guid.NewGuid(); var admin = Guid.NewGuid(); var member = Guid.NewGuid(); var global = Guid.NewGuid(); var target = Guid.NewGuid(); var offline = Guid.NewGuid(); var secondPerson = Guid.NewGuid(); var foreignPerson = Guid.NewGuid();
        const string password = "Valid-test!123"; const string invitedEmail = "invited@example.test";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(); var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            foreach (var (id, email) in new[] { (admin, "admin@example.test"), (member, "member@example.test"), (global, "global@example.test") })
                Assert.True((await users.CreateAsync(new ApplicationUser { Id = id, UserName = email, Email = email, EmailConfirmed = true }, password)).Succeeded);
            Assert.True((await roles.CreateAsync(new IdentityRole<Guid>("GlobalAdministrator"))).Succeeded);
            Assert.True((await users.AddToRoleAsync((await users.FindByIdAsync(global.ToString()))!, "GlobalAdministrator")).Succeeded);
            var db = scope.ServiceProvider.GetRequiredService<CommunityDbContext>(); db.Communities.AddRange(new Community(community, "A", "UTC"), new Community(other, "B", "UTC"));
            db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, admin, true), MembershipFixtures.Create(db, other, admin, true), MembershipFixtures.Create(db, community, member));
            db.People.AddRange(new Person(community, target, "Invited person", "contact@example.test"), new Person(community, offline, "Offline person", null),
                new Person(community, secondPerson, "Different person same contact", "contact@example.test"), new Person(other, foreignPerson, "Other community person", null)); await db.SaveChangesAsync();
        }
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") }); await Login(client, "admin@example.test", password);
        var root = $"/api/communities/{community}"; var targetPath = root + $"/users/{target}";
        var initial = await client.GetFromJsonAsync<JsonElement>(targetPath); Assert.Equal(JsonValueKind.Null, initial.GetProperty("userId").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, root + "/invitations", new { email = invitedEmail })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post(client, root + "/invitations", new { personId = foreignPerson, email = invitedEmail })).StatusCode);
        var invitation = await Post(client, root + "/invitations", new { personId = target, email = invitedEmail }); invitation.EnsureSuccessStatusCode(); var token = (await invitation.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        var pending = await client.GetFromJsonAsync<JsonElement>(targetPath); var invitationId = pending.GetProperty("invitationId").GetGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(targetPath + $"/invitations/{invitationId}/revoke", new { version = 1, reason = "Test" })).StatusCode);
        (await Post(client, targetPath + $"/invitations/{invitationId}/revoke", new { version = 1, reason = "Replace invitation" })).EnsureSuccessStatusCode();
        using var invited = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.NotFound, (await Post(invited, "/api/invitations/accept", new { token, password })).StatusCode);
        invitation = await Post(client, root + "/invitations", new { personId = target, email = invitedEmail }); invitation.EnsureSuccessStatusCode(); token = (await invitation.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        (await Post(invited, "/api/invitations/accept", new { token, password })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await Post(invited, "/api/invitations/accept", new { token, password })).StatusCode);
        await Login(invited, invitedEmail, password);
        var accepted = await client.GetFromJsonAsync<JsonElement>(targetPath); Assert.True(accepted.GetProperty("isEnabled").GetBoolean()); Assert.False(accepted.GetProperty("isAdministrator").GetBoolean()); Assert.Equal(invitedEmail, accepted.GetProperty("loginEmail").GetString());
        Assert.Equal(JsonValueKind.Null, (await client.GetFromJsonAsync<JsonElement>(root + $"/users/{offline}")).GetProperty("userId").ValueKind);
        Assert.Equal(JsonValueKind.Null, (await client.GetFromJsonAsync<JsonElement>(root + $"/users/{secondPerson}")).GetProperty("userId").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, (await invited.GetAsync(root + "/users")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await invited.GetAsync(targetPath + "/history")).StatusCode);
        (await Post(client, targetPath, new { version = 1, enabled = false, reason = "Disable only this community" }, HttpMethod.Put)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await invited.GetAsync(root + "/properties")).StatusCode);
        Assert.Empty((await invited.GetFromJsonAsync<JsonElement[]>("/api/session/communities"))!);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(client, targetPath, new { version = 1, enabled = true, reason = "Stale" }, HttpMethod.Put)).StatusCode);
        (await Post(client, targetPath, new { version = 2, enabled = true, reason = "Enable access" }, HttpMethod.Put)).EnsureSuccessStatusCode();
        var otherInvite = await Post(client, $"/api/communities/{other}/invitations", new { personId = foreignPerson, email = invitedEmail }); otherInvite.EnsureSuccessStatusCode();
        var otherToken = (await otherInvite.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        (await Post(invited, "/api/invitations/accept", new { token = otherToken })).EnsureSuccessStatusCode();
        Assert.Equal(2, (await invited.GetFromJsonAsync<JsonElement[]>("/api/session/communities"))!.Length);
        (await Post(client, targetPath, new { version = 3, enabled = false, reason = "Keep other community access" }, HttpMethod.Put)).EnsureSuccessStatusCode();
        Assert.Equal(other, Assert.Single((await invited.GetFromJsonAsync<JsonElement[]>("/api/session/communities"))!).GetProperty("id").GetGuid());
        using var globalClient = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") }); await Login(globalClient, "global@example.test", password);
        Assert.Equal(HttpStatusCode.OK, (await globalClient.GetAsync(root + "/users")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(globalClient, targetPath, new { version = 4, enabled = true, reason = "Global administrators administer every community" }, HttpMethod.Put)).StatusCode);
        Assert.True((await globalClient.GetFromJsonAsync<JsonElement>("/api/session/capabilities")).GetProperty("canCreateCommunity").GetBoolean());
        await using var verify = factory.Services.CreateAsyncScope(); var final = verify.ServiceProvider.GetRequiredService<CommunityDbContext>();
        Assert.Equal(4, await final.Users.CountAsync()); Assert.Equal(target, (await final.CommunityMemberships.IgnoreQueryFilters().SingleAsync(m => m.CommunityId == community && m.UserId == accepted.GetProperty("userId").GetGuid())).PersonId);
        Assert.Equal(0, await final.CommunityMemberships.IgnoreQueryFilters().CountAsync(m => m.PersonId == offline || m.PersonId == secondPerson));
        Assert.NotEmpty(await final.CommunityAccessAudits.ToListAsync());
    }
    private static async Task<HttpResponseMessage> Post(HttpClient client, string path, object body, HttpMethod? method = null)
    {
        var token = await client.GetFromJsonAsync<JsonElement>("/api/session/csrf"); using var request = new HttpRequestMessage(method ?? HttpMethod.Post, path) { Content = JsonContent.Create(body) }; request.Headers.Add("X-CSRF-TOKEN", token.GetProperty("token").GetString()); return await client.SendAsync(request);
    }
    private static async Task Login(HttpClient client, string email, string password) => (await Post(client, "/api/session/login", new { email, password })).EnsureSuccessStatusCode();
}
