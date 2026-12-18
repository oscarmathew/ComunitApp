using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.People;
using ComunitApp.Domain.Ownerships;
using ComunitApp.Infrastructure.Services;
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
        var property = Guid.NewGuid();
        var receipt = Guid.NewGuid();
        var dueDate = new DateOnly(2024, 2, 1);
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
            var ownership = new Ownership(community, Guid.NewGuid(), property, person,
                new(2023, 1, 1), actor, DateTimeOffset.UtcNow);
            db.Properties.Add(new Property(community, property, "1-1", PropertyKind.Residential));
            db.Ownerships.Add(ownership);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO assessment_receipts
                    (community,property,id,version,reference,due_date,amount,ownership,payer_name,actor)
                VALUES ({community},{property},{receipt},1,'Derrama fictícia',{dueDate},42.50,{ownership.Id},
                    'Titular fictici',{actor})
                """);
        }

        using var admin = await LoginAsync(factory, "sepa-admin@example.test");
        using var resident = await LoginAsync(factory, "sepa-member@example.test");
        var root = $"/api/communities/{community}/sepa-mandates";
        var input = new
        {
            requestId = Guid.NewGuid(), personId = person, creditorIdentifier = "ES37000A00000000",
            reference = "MANDAT-TEST-1", signedOn = "2024-01-15", iban = TestIban, evidenceReference = "Arxiu fictici 1",
            holderName = "Titular fictici",
        };

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(root, input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(resident, root, input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(admin, root, input with { personId = otherPerson })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, root, input with { signedOn = "2099-12-31" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, root, input with { holderName = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, root, input with { holderName = "Fruites € Verdures" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, root, input with { holderName = new string('a', 71) })).StatusCode);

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
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, root, input with { holderName = "Un altre titular" })).StatusCode);
        Assert.Equal(("Titular fictici", 1), (JsonDocument.Parse(json).RootElement.GetProperty("holderName").GetString(),
            JsonDocument.Parse(json).RootElement.GetProperty("holderVersion").GetInt32()));

        // The account holder may differ from the owner; each change is verified, reasoned and versioned.
        var holders = $"{root}/{input.requestId}/holders";
        var change = new
        {
            requestId = Guid.NewGuid(), version = 1, name = "Cònjuge fictici", evidenceReference = "Arxiu fictici 2",
            reason = "Compte del cònjuge", verified = true,
        };
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(resident, holders, change)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(admin, $"{root}/{Guid.NewGuid()}/holders", change)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await SendAsync(admin, holders.Replace(community.ToString(), other.ToString()), change)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, holders, change with { verified = false })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, holders, change with { reason = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, holders, change with { name = "Fruites € Verdures" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, holders, change with { version = 2 })).StatusCode);
        using var changed = await SendAsync(admin, holders, change);
        changed.EnsureSuccessStatusCode();
        Assert.True(changed.Headers.CacheControl!.NoStore);
        var changedJson = await changed.Content.ReadAsStringAsync();
        var changedView = JsonDocument.Parse(changedJson).RootElement;
        Assert.Equal(("Cònjuge fictici", 2),
            (changedView.GetProperty("holderName").GetString(), changedView.GetProperty("holderVersion").GetInt32()));
        Assert.Equal(changedJson, await (await SendAsync(admin, holders, change)).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, holders, change with { name = "Un altre" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await SendAsync(admin, holders, change with { requestId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await resident.GetAsync(holders)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.GetAsync(holders.Replace(community.ToString(), other.ToString()))).StatusCode);
        using var history = await admin.GetAsync(holders);
        history.EnsureSuccessStatusCode();
        Assert.True(history.Headers.CacheControl!.NoStore);
        Assert.Equal(new (int, string?, string?, Guid)[]
        {
            (2, "Cònjuge fictici", "Compte del cònjuge", actor),
            (1, "Titular fictici", null, actor),
        }, (await history.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().Select(row => (
            row.GetProperty("version").GetInt32(), row.GetProperty("name").GetString(),
            row.GetProperty("reason").GetString(), row.GetProperty("actor").GetGuid())).ToArray());

        var collectionDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10);
        var previewPath = $"/api/communities/{community}/sepa-batches/preview?creditorIdentifier={input.creditorIdentifier}"
            + $"&from={dueDate:yyyy-MM-dd}&to={dueDate:yyyy-MM-dd}&collectionDate={collectionDate:yyyy-MM-dd}";
        Assert.Equal(HttpStatusCode.NotFound, (await resident.GetAsync(previewPath)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.GetAsync(previewPath.Replace(community.ToString(), other.ToString()))).StatusCode);
        using var prepared = await admin.GetAsync(previewPath);
        prepared.EnsureSuccessStatusCode();
        Assert.True(prepared.Headers.CacheControl!.NoStore);
        var preview = await prepared.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, preview.GetProperty("readyCount").GetInt32());
        Assert.Equal("42.50", preview.GetProperty("total").GetString());
        var candidate = Assert.Single(preview.GetProperty("items").EnumerateArray());
        Assert.Equal(receipt, candidate.GetProperty("id").GetGuid());
        Assert.Equal(input.reference, candidate.GetProperty("mandateReference").GetString());
        Assert.Equal("•••• 9022", candidate.GetProperty("maskedIban").GetString());
        Assert.DoesNotContain(TestIban, preview.GetRawText());

        var duplicate = input with { requestId = Guid.NewGuid(), reference = "MANDAT-TEST-2" };
        (await SendAsync(admin, root, duplicate)).EnsureSuccessStatusCode();
        var ambiguous = await admin.GetFromJsonAsync<JsonElement>(previewPath);
        Assert.Equal(1, ambiguous.GetProperty("blockedCount").GetInt32());
        Assert.Equal("0.00", ambiguous.GetProperty("total").GetString());
        Assert.Equal("ambiguous", Assert.Single(ambiguous.GetProperty("items").EnumerateArray()).GetProperty("blocker").GetString());
        (await SendAsync(admin, $"{root}/{duplicate.requestId}/revocations", new { reason = "Duplicat" })).EnsureSuccessStatusCode();

        var revoke = $"{root}/{input.requestId}/revocations";
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(resident, revoke, new { reason = "Baixa" })).StatusCode);
        (await SendAsync(admin, revoke, new { reason = "Baixa" })).EnsureSuccessStatusCode();
        (await SendAsync(admin, revoke, new { reason = "Baixa" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, revoke, new { reason = "Altres" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, holders,
            change with { requestId = Guid.NewGuid(), version = 2, name = "Titular posterior" })).StatusCode);

        var list = root + "?personId=" + person;
        Assert.Equal(HttpStatusCode.NotFound, (await resident.GetAsync(list)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/communities/{other}/sepa-mandates?personId={person}")).StatusCode);
        var missing = await admin.GetFromJsonAsync<JsonElement>(previewPath);
        Assert.Equal("missing", Assert.Single(missing.GetProperty("items").EnumerateArray()).GetProperty("blocker").GetString());
        var item = Assert.Single((await admin.GetFromJsonAsync<JsonElement>(list)).GetProperty("items").EnumerateArray(),
            row => row.GetProperty("id").GetGuid() == input.requestId);
        Assert.Equal(actor, item.GetProperty("revokedBy").GetGuid());
        Assert.Equal("Baixa", item.GetProperty("revocationReason").GetString());
        Assert.DoesNotContain(TestIban, item.GetRawText());

        await using var context = fixture.Context();
        var stored = await context.SepaMandates.SingleAsync(m => m.Id == input.requestId);
        Assert.DoesNotContain(TestIban, Encoding.ASCII.GetString(stored.ProtectedIban));
        Assert.Equal("9022", stored.IbanEnding);
        Assert.Equal(actor, stored.CreatedBy);
        Assert.Equal(actor, stored.RevokedBy);
        await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlRawAsync("""UPDATE "SepaMandates" SET "RevocationReason" = 'Canvi'"""));
        await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlRawAsync("""DELETE FROM "SepaMandates" """));
        await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlRawAsync("UPDATE sepa_mandate_holders SET name = 'Canvi'"));
        await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlRawAsync("DELETE FROM sepa_mandate_holders"));
    }

    [Fact]
    public void CiphertextUsesTheDedicatedKeyAndIsBoundToTheMandate()
    {
        var config = new ConfigurationManager();
        var community = Guid.NewGuid();
        var mandate = Guid.NewGuid();
        var protection = new SepaIbanProtection(config);
        Assert.Throws<SepaKeyUnavailableException>(() => protection.Protect(community, mandate, TestIban));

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
