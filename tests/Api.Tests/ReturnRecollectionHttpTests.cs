using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class ReturnRecollectionHttpTests
{
    private const string Password = "Fictional-recollect!123";

    [PostgresFact]
    public async Task OnlyAdministratorsCanApproveAReturnWithAValidNoteAndCsrf()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString));
        var community = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var member = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (var (id, email) in new[] { (actor, "recollect-admin@example.test"), (member, "recollect-member@example.test") })
                Assert.True((await users.CreateAsync(new ApplicationUser
                {
                    Id = id, Email = email, UserName = email, EmailConfirmed = true,
                }, Password)).Succeeded);

            var db = scope.ServiceProvider.GetRequiredService<CommunityDbContext>();
            db.Communities.Add(new Community(community, "Comunitat fictícia", "Europe/Madrid"));
            db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, actor, true),
                MembershipFixtures.Create(db, community, member));
            await db.SaveChangesAsync();
        }

        using var admin = await LoginAsync(factory, "recollect-admin@example.test");
        using var resident = await LoginAsync(factory, "recollect-member@example.test");
        var path = $"/api/communities/{community}/bank-returns/{Guid.NewGuid()}/recollection";

        using (var blank = await SendAsync(admin, path, new { note = "   " }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
            var problem = await blank.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("sepa.recollection.note.invalid", problem.GetProperty("errors").GetProperty("note")[0].GetString());
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, path, new { note = new string('x', 1001) })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(admin, path, new { note = "Revisat" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(resident, path, new { note = "Revisat" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PostAsJsonAsync(path, new { note = "Revisat" })).StatusCode);
    }

    private static async Task<HttpClient> LoginAsync(WebApplicationFactory<Program> factory, string email)
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var login = await SendAsync(client, "/api/session/login", new { email, password = Password });
        login.EnsureSuccessStatusCode();
        return client;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string path, object body)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/session/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        return await client.SendAsync(request);
    }
}
