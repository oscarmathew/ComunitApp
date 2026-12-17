using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class BankAccountPreferenceHttpTests
{
    private const string Password = "Fictional-preferred!123";

    [PostgresFact]
    public async Task AdminKeepsAtMostOnePreferredAccountPerCommunity()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString));
        var community = Guid.NewGuid();
        var other = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var member = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var foreign = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (var (id, email) in new[] { (actor, "preferred-admin@example.test"), (member, "preferred-member@example.test") })
                Assert.True((await users.CreateAsync(new ApplicationUser
                {
                    Id = id, Email = email, UserName = email, EmailConfirmed = true,
                }, Password)).Succeeded);

            var db = scope.ServiceProvider.GetRequiredService<CommunityDbContext>();
            db.Communities.AddRange(new Community(community, "Comunitat fictícia", "Europe/Madrid"),
                new Community(other, "Una altra", "Europe/Madrid"));
            db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, actor, true),
                MembershipFixtures.Create(db, community, member), MembershipFixtures.Create(db, other, actor, true));
            var at = DateTimeOffset.UtcNow;
            db.BankAccounts.AddRange(new BankAccount(community, first, "Compte A", actor, at),
                new BankAccount(community, second, "Compte B", actor, at),
                new BankAccount(other, foreign, "Compte aliè", actor, at));
            await db.SaveChangesAsync();
        }

        using var admin = await LoginAsync(factory, "preferred-admin@example.test");
        using var resident = await LoginAsync(factory, "preferred-member@example.test");
        var root = $"/api/communities/{community}/bank-accounts";

        Assert.All((await PreferredFlagsAsync(admin, root)).Values, Assert.False);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(resident, $"{root}/{first}/preferred", new { preferred = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(admin, $"{root}/{foreign}/preferred", new { preferred = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(admin, $"{root}/{Guid.NewGuid()}/preferred", new { preferred = true })).StatusCode);

        using (var marked = await SendAsync(admin, $"{root}/{first}/preferred", new { preferred = true }))
        {
            marked.EnsureSuccessStatusCode();
            var body = await marked.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(first, body.GetProperty("id").GetGuid());
            Assert.True(body.GetProperty("isPreferred").GetBoolean());
        }
        using (var repeated = await SendAsync(admin, $"{root}/{first}/preferred", new { preferred = true }))
            repeated.EnsureSuccessStatusCode();
        Assert.Equal(new Dictionary<Guid, bool> { [first] = true, [second] = false }, await PreferredFlagsAsync(admin, root));

        (await SendAsync(admin, $"{root}/{second}/preferred", new { preferred = true })).EnsureSuccessStatusCode();
        Assert.Equal(new Dictionary<Guid, bool> { [first] = false, [second] = true }, await PreferredFlagsAsync(admin, root));

        (await SendAsync(admin, $"{root}/{first}/preferred", new { preferred = false })).EnsureSuccessStatusCode();
        Assert.Equal(new Dictionary<Guid, bool> { [first] = false, [second] = true }, await PreferredFlagsAsync(admin, root));

        (await SendAsync(admin, $"{root}/{second}/preferred", new { preferred = false })).EnsureSuccessStatusCode();
        Assert.All((await PreferredFlagsAsync(admin, root)).Values, Assert.False);

        (await SendAsync(admin, $"/api/communities/{other}/bank-accounts/{foreign}/preferred", new { preferred = true })).EnsureSuccessStatusCode();
        (await SendAsync(admin, $"{root}/{first}/preferred", new { preferred = true })).EnsureSuccessStatusCode();
        await using var context = fixture.Context();
        Assert.Equal(2, await context.BankAccounts.CountAsync(account => account.IsPreferred));

        await using var raw = fixture.Context();
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => raw.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE "BankAccounts" SET "IsPreferred" = TRUE WHERE "CommunityId" = {community}"""));
    }

    private static async Task<Dictionary<Guid, bool>> PreferredFlagsAsync(HttpClient client, string root)
    {
        var rows = await client.GetFromJsonAsync<JsonElement>(root);
        return rows.GetProperty("items").EnumerateArray().ToDictionary(row => row.GetProperty("id").GetGuid(), row => row.GetProperty("isPreferred").GetBoolean());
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
