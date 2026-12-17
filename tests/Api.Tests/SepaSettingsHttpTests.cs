using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Collections;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class SepaSettingsHttpTests
{
    private const string Password = "Fictional-creditor!123";
    private const string TestIban = "ES4421000418499090909022";
    private const string OtherIban = "ES8421000000661234567890";
    private const string CreditorIdentifier = "ES37000A00000000";

    [PostgresFact]
    public async Task AdminKeepsAVersionedCreditorProfileWithoutExposingTheAccount()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString)
            .UseSetting(SepaIbanProtection.KeySetting, key));
        var community = Guid.NewGuid();
        var other = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var member = Guid.NewGuid();
        var account = Guid.NewGuid();
        var secondAccount = Guid.NewGuid();
        var foreignAccount = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (var (id, email) in new[] { (actor, "creditor-admin@example.test"), (member, "creditor-member@example.test") })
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
            db.BankAccounts.AddRange(new BankAccount(community, account, "Compte de cobrament", actor, at),
                new BankAccount(community, secondAccount, "Compte de reserva", actor, at),
                new BankAccount(other, foreignAccount, "Compte aliè", actor, at));
            await db.SaveChangesAsync();
        }

        using var admin = await LoginAsync(factory, "creditor-admin@example.test");
        using var resident = await LoginAsync(factory, "creditor-member@example.test");
        var root = $"/api/communities/{community}/sepa-settings";
        var input = new
        {
            expectedVersion = 0, bankAccountId = account, creditorName = "Comunitat Teatre Fictícia",
            creditorIdentifier = " es37000a00000000 ", presenterName = (string?)null, presenterIdentifier = (string?)null,
            iban = (string?)"ES44 2100 0418 4990 9090 9022",
        };

        Assert.Equal(HttpStatusCode.NotFound, (await resident.GetAsync(root)).StatusCode);
        var empty = await admin.GetFromJsonAsync<JsonElement>(root);
        Assert.Equal(0, empty.GetProperty("version").GetInt32());
        Assert.Equal(JsonValueKind.Null, empty.GetProperty("maskedIban").ValueKind);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(root, input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(resident, root, input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await SendAsync(admin, $"/api/communities/{Guid.NewGuid()}/sepa-settings", input)).StatusCode);
        await AssertInvalidAsync(admin, root, input with { bankAccountId = foreignAccount }, "bankAccountId", "sepa.settings.account.notFound");
        await AssertInvalidAsync(admin, root, input with { creditorIdentifier = "ES37000A00000001" }, "creditorIdentifier", "sepa.creditorIdentifier.invalid");
        await AssertInvalidAsync(admin, root, input with { creditorName = "Comunitat € Teatre" }, "creditorName", "sepa.settings.name.invalid");
        await AssertInvalidAsync(admin, root, input with { presenterName = "Gestoria" }, "presenterIdentifier", "sepa.settings.presenter.incomplete");
        // Combining marks are dropped in the bank file but would still be stored, so the stored text must fit too.
        var decomposed = string.Concat(Enumerable.Repeat("Q\u0301", SepaCreditorProfile.NameLength));
        Assert.NotNull(SpanishSepaData.NormalizeText(decomposed, SepaCreditorProfile.NameLength));
        await AssertInvalidAsync(admin, root, input with { creditorName = decomposed }, "creditorName", "sepa.settings.name.invalid");
        await AssertInvalidAsync(admin, root, input with { presenterName = decomposed, presenterIdentifier = CreditorIdentifier },
            "presenterName", "sepa.settings.name.invalid");
        Assert.NotNull(SpanishSepaData.NormalizeIban("ES4001820000900000000000"));
        await AssertInvalidAsync(admin, root, input with { iban = "ES4001820000900000000000" }, "iban", "sepa.iban.invalid");
        await AssertInvalidAsync(admin, root, input with { iban = null }, "iban", "sepa.iban.required");

        using var created = await SendAsync(admin, root, input);
        created.EnsureSuccessStatusCode();
        Assert.True(created.Headers.CacheControl!.NoStore);
        var json = await created.Content.ReadAsStringAsync();
        Assert.DoesNotContain("9090909022", json);
        var first = JsonDocument.Parse(json).RootElement;
        Assert.Equal(1, first.GetProperty("version").GetInt32());
        Assert.Equal("•••• 9022", first.GetProperty("maskedIban").GetString());
        Assert.Equal(CreditorIdentifier, first.GetProperty("creditorIdentifier").GetString());
        Assert.Equal("Compte de cobrament", first.GetProperty("bankAccountName").GetString());
        Assert.Equal(actor, first.GetProperty("updatedBy").GetGuid());

        using var retry = await SendAsync(admin, root, input);
        Assert.Equal(json, await retry.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict,
            (await SendAsync(admin, root, input with { creditorName = "Canvi concurrent" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await SendAsync(admin, root, input with { expectedVersion = 7, creditorName = "Versio inventada" })).StatusCode);

        var renameInput = input with
        {
            expectedVersion = 1, iban = (string?)null, presenterName = "Gestoria Fictícia".Normalize(NormalizationForm.FormD),
            presenterIdentifier = CreditorIdentifier,
        };
        using var renamed = await SendAsync(admin, root, renameInput);
        renamed.EnsureSuccessStatusCode();
        var secondJson = await renamed.Content.ReadAsStringAsync();
        var second = JsonDocument.Parse(secondJson).RootElement;
        Assert.Equal(2, second.GetProperty("version").GetInt32());
        Assert.Equal("•••• 9022", second.GetProperty("maskedIban").GetString());
        Assert.Equal("Gestoria Fictícia", second.GetProperty("presenterName").GetString());
        using var renamedRetry = await SendAsync(admin, root, renameInput);
        Assert.Equal(secondJson, await renamedRetry.Content.ReadAsStringAsync());

        await AssertInvalidAsync(admin, root, input with { expectedVersion = 2, bankAccountId = secondAccount, iban = null },
            "iban", "sepa.iban.required");
        using var moved = await SendAsync(admin, root, input with { expectedVersion = 2, bankAccountId = secondAccount, iban = OtherIban });
        moved.EnsureSuccessStatusCode();
        var third = await moved.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3, third.GetProperty("version").GetInt32());
        Assert.Equal("•••• 7890", third.GetProperty("maskedIban").GetString());
        Assert.Equal(JsonValueKind.Null, third.GetProperty("presenterName").ValueKind);
        Assert.Equal(third.GetRawText(), (await admin.GetFromJsonAsync<JsonElement>(root)).GetRawText());

        var replaceIban = input with { expectedVersion = 3, bankAccountId = secondAccount, iban = (string?)TestIban };
        using var replaced = await SendAsync(admin, root, replaceIban);
        replaced.EnsureSuccessStatusCode();
        var fourthJson = await replaced.Content.ReadAsStringAsync();
        Assert.Equal(4, JsonDocument.Parse(fourthJson).RootElement.GetProperty("version").GetInt32());
        using var replacedRetry = await SendAsync(admin, root, replaceIban);
        Assert.Equal(fourthJson, await replacedRetry.Content.ReadAsStringAsync());
        // Another administrator's tab still on version 3 cannot confirm a profile whose IBAN has changed.
        Assert.Equal(HttpStatusCode.Conflict,
            (await SendAsync(admin, root, replaceIban with { iban = null })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await SendAsync(admin, root, replaceIban with { expectedVersion = 2 })).StatusCode);
        Assert.Equal(0, (await admin.GetFromJsonAsync<JsonElement>($"/api/communities/{other}/sepa-settings"))
            .GetProperty("version").GetInt32());

        await using var context = fixture.Context();
        var stored = await context.SepaCreditorProfiles.Where(row => row.CommunityId == community)
            .OrderBy(row => row.Version).ToListAsync();
        Assert.Equal([1, 2, 3, 4], stored.Select(row => row.Version));
        Assert.Equal(stored[0].ProtectedIban, stored[1].ProtectedIban);
        foreach (var row in stored)
        {
            Assert.DoesNotContain("9090909022", Encoding.ASCII.GetString(row.ProtectedIban));
            Assert.DoesNotContain("1234567890", Encoding.ASCII.GetString(row.ProtectedIban));
        }
        var protection = new SepaIbanProtection(new ConfigurationManager { [SepaIbanProtection.KeySetting] = key });
        Assert.True(protection.MatchesCreditorAccount(community, secondAccount, stored[2].ProtectedIban, OtherIban));

        await AuditAssertions.AssertAppendOnlyAsync(context.SepaCreditorProfiles);
        await Assert.ThrowsAsync<PostgresException>(() =>
            context.GetService<IMigrator>().MigrateAsync("20261217010648_SepaMandates"));
        await context.GetService<IMigrator>().MigrateAsync();
        Assert.Equal(4, await context.SepaCreditorProfiles.CountAsync(row => row.CommunityId == community));
    }

    [PostgresFact]
    public async Task ConcurrentFirstSavesProduceOneVersionAndAMissingKeyPersistsNothing()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var community = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var account = Guid.NewGuid();
        await using (var db = fixture.Context())
        {
            db.Users.Add(new ApplicationUser { Id = actor, Email = "creditor-race@example.test", UserName = "creditor-race@example.test" });
            db.Communities.Add(new Community(community, "Comunitat fictícia", "Europe/Madrid"));
            db.CommunityMemberships.Add(MembershipFixtures.Create(db, community, actor, true));
            db.BankAccounts.Add(new BankAccount(community, account, "Compte", actor, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        var input = new SaveSepaSettings(0, account, "Comunitat", CreditorIdentifier, null, null, TestIban);
        await using (var noKey = fixture.Context())
        {
            var repository = new SepaSettingsRepository(noKey, new SepaIbanProtection(new ConfigurationManager()));
            await Assert.ThrowsAsync<SepaKeyUnavailableException>(() =>
                repository.SaveAsync(community, actor, input, DateTimeOffset.UtcNow, default));
        }
        await using (var check = fixture.Context())
            Assert.Equal(0, await check.SepaCreditorProfiles.CountAsync());

        var config = new ConfigurationManager { [SepaIbanProtection.KeySetting] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) };
        async Task<Outcome<SepaSettingsView>> SaveConcurrently(string name)
        {
            await using var context = fixture.Context();
            return await new SepaSettingsRepository(context, new SepaIbanProtection(config))
                .SaveAsync(community, actor, input with { CreditorName = name }, DateTimeOffset.UtcNow, default);
        }
        var writes = await Task.WhenAll(SaveConcurrently("Comunitat A"), SaveConcurrently("Comunitat B"));
        Assert.Single(writes, write => write.Error is null);
        Assert.Single(writes, write => write.Error == Failure.Conflict);
        await using var final = fixture.Context();
        Assert.Equal(1, Assert.Single(await final.SepaCreditorProfiles.ToListAsync()).Version);
    }

    [Fact]
    public void CreditorCiphertextIsBoundToItsOwnContext()
    {
        var community = Guid.NewGuid();
        var account = Guid.NewGuid();
        var protection = new SepaIbanProtection(new ConfigurationManager
        {
            [SepaIbanProtection.KeySetting] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        });
        var envelope = protection.ProtectCreditorAccount(community, account, TestIban);
        Assert.Equal(SepaCreditorProfile.IbanEnvelopeLength, envelope.Length);
        Assert.True(protection.MatchesCreditorAccount(community, account, envelope, TestIban));
        Assert.False(protection.MatchesCreditorAccount(community, account, envelope, OtherIban));
        Assert.ThrowsAny<CryptographicException>(() => protection.MatchesCreditorAccount(community, Guid.NewGuid(), envelope, TestIban));
        Assert.ThrowsAny<CryptographicException>(() => protection.Matches(community, account, envelope, TestIban));
        var mandate = protection.Protect(community, account, TestIban);
        Assert.ThrowsAny<CryptographicException>(() => protection.MatchesCreditorAccount(community, account, mandate, TestIban));
    }

    private static async Task AssertInvalidAsync(HttpClient client, string path, object body, string field, string code)
    {
        using var response = await SendAsync(client, path, body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(code, problem.GetProperty("errors").GetProperty(field)[0].GetString());
    }

    private static async Task<HttpClient> LoginAsync(WebApplicationFactory<Program> factory, string email)
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var login = await SendAsync(client, "/api/session/login", new { email, password = Password }, HttpMethod.Post);
        login.EnsureSuccessStatusCode();
        return client;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string path, object body, HttpMethod? method = null)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/session/csrf");
        using var request = new HttpRequestMessage(method ?? HttpMethod.Put, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        return await client.SendAsync(request);
    }
}
