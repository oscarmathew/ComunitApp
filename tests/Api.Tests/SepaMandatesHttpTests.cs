using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.People;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Collections;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class SepaMandatesHttpTests
{
    private const string Password = "Fictional-mandates!123";
    private const string TestIban = "ES4421000418499090909022";

    [PostgresFact]
    public async Task AdminRegistersAndRevokesAnEncryptedMandateWithoutExposingTheAccount()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString)
            .UseSetting(SepaIbanProtection.KeySetting, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))));
        var community = Guid.NewGuid();
        var other = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var member = Guid.NewGuid();
        var person = Guid.NewGuid();
        var otherPerson = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (var (id, email) in new[] { (actor, "sepa-admin@example.test"), (member, "sepa-member@example.test") })
                Assert.True((await users.CreateAsync(new ApplicationUser
                {
                    Id = id, Email = email, UserName = email, EmailConfirmed = true,
                }, Password)).Succeeded);

            var db = scope.ServiceProvider.GetRequiredService<CommunityDbContext>();
            db.Communities.AddRange(new Community(community, "Comunitat fictícia", "Europe/Madrid"),
                new Community(other, "Una altra", "Europe/Madrid"));
            db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, actor, true),
                MembershipFixtures.Create(db, community, member));
            db.People.AddRange(new Person(community, person, "Titular fictici", null),
                new Person(other, otherPerson, "Un altre", null));
            await db.SaveChangesAsync();
        }

        using var admin = await LoginAsync(factory, "sepa-admin@example.test");
        using var resident = await LoginAsync(factory, "sepa-member@example.test");
        var root = $"/api/communities/{community}/sepa-mandates";
        var input = new
        {
            requestId = Guid.NewGuid(), personId = person, creditorIdentifier = "ES37000A00000000",
            reference = "MANDAT-TEST-1", signedOn = "2024-01-15", iban = TestIban, evidenceReference = "Arxiu fictici 1",
        };

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(root, input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(resident, root, input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(admin, root, input with { personId = otherPerson })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, root, input with { signedOn = "2099-12-31" })).StatusCode);

        using var created = await SendAsync(admin, root, input);
        created.EnsureSuccessStatusCode();
        Assert.True(created.Headers.CacheControl!.NoStore);
        var json = await created.Content.ReadAsStringAsync();
        Assert.DoesNotContain(TestIban, json);
        Assert.Equal("•••• 9022", JsonDocument.Parse(json).RootElement.GetProperty("maskedIban").GetString());
        using var retry = await SendAsync(admin, root, input);
        Assert.Equal(json, await retry.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, root, input with { iban = "ES1421000418409090909033" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, root, input with { requestId = Guid.NewGuid() })).StatusCode);

        var revoke = $"{root}/{input.requestId}/revocations";
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(resident, revoke, new { reason = "Baixa" })).StatusCode);
        (await SendAsync(admin, revoke, new { reason = "Baixa" })).EnsureSuccessStatusCode();
        (await SendAsync(admin, revoke, new { reason = "Baixa" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, revoke, new { reason = "Altres" })).StatusCode);

        var list = root + "?personId=" + person;
        Assert.Equal(HttpStatusCode.NotFound, (await resident.GetAsync(list)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/communities/{other}/sepa-mandates?personId={person}")).StatusCode);
        var item = Assert.Single((await admin.GetFromJsonAsync<JsonElement>(list)).GetProperty("items").EnumerateArray());
        Assert.Equal(actor, item.GetProperty("revokedBy").GetGuid());
        Assert.Equal("Baixa", item.GetProperty("revocationReason").GetString());
        Assert.DoesNotContain(TestIban, item.GetRawText());

        await using var context = fixture.Context();
        var stored = await context.SepaMandates.SingleAsync();
        Assert.DoesNotContain(TestIban, Encoding.ASCII.GetString(stored.ProtectedIban));
        Assert.Equal("9022", stored.IbanEnding);
        Assert.Equal(actor, stored.CreatedBy);
        Assert.Equal(actor, stored.RevokedBy);
        await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlRawAsync("""UPDATE "SepaMandates" SET "RevocationReason" = 'Canvi'"""));
        await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlRawAsync("""DELETE FROM "SepaMandates" """));
    }

    [Fact]
    public void CiphertextUsesTheDedicatedKeyAndIsBoundToTheMandate()
    {
        var config = new ConfigurationManager();
        var community = Guid.NewGuid();
        var mandate = Guid.NewGuid();
        var protection = new SepaIbanProtection(config);
        Assert.Throws<InvalidOperationException>(() => protection.Protect(community, mandate, TestIban));

        config[SepaIbanProtection.KeySetting] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var envelope = protection.Protect(community, mandate, TestIban);
        Assert.False(envelope.SequenceEqual(protection.Protect(community, mandate, TestIban)));
        Assert.True(protection.Matches(community, mandate, envelope, TestIban));
        Assert.False(protection.Matches(community, mandate, envelope, "ES1421000418409090909033"));
        Assert.ThrowsAny<CryptographicException>(() => protection.Matches(Guid.NewGuid(), mandate, envelope, TestIban));
        Assert.ThrowsAny<CryptographicException>(() => protection.Matches(community, Guid.NewGuid(), envelope, TestIban));
    }

    private static async Task<HttpClient> LoginAsync(WebApplicationFactory<Program> factory, string email)
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        (await SendAsync(client, "/api/session/login", new { email, password = Password })).EnsureSuccessStatusCode();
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
