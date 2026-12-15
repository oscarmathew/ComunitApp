using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Finance;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class StatementDeleteHttpTests
{
    [PostgresFact]
    public async Task OnlyFullyPendingStatementsCanBeDeletedAndTheDeletionIsAudited()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString));
        var community = Guid.NewGuid(); var other = Guid.NewGuid(); var admin = Guid.NewGuid(); var member = Guid.NewGuid(); var account = Guid.NewGuid();
        const string password = "Fictional-test!123";
        Guid pending, reviewed, reviewedRow;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (var (id, email) in new[] { (admin, "admin@example.test"), (member, "member@example.test") })
                Assert.True((await users.CreateAsync(new ApplicationUser { Id = id, UserName = email, Email = email, EmailConfirmed = true }, password)).Succeeded);
            var db = scope.ServiceProvider.GetRequiredService<CommunityDbContext>();
            db.Communities.AddRange(new Community(community, "A", "UTC"), new Community(other, "B", "UTC"));
            db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, admin, true), MembershipFixtures.Create(db, community, member));
            var bank = new BankAccount(community, account, "Fictici", admin, DateTimeOffset.UtcNow);
            db.BankAccounts.Add(bank);
            await db.SaveChangesAsync();
            pending = (await CollectionFixtures.ImportAsync(db, bank, "-10.00")).Batch;
            var second = await CollectionFixtures.ImportAsync(db, bank, "-20.00");
            reviewed = second.Batch; reviewedRow = second.Row;
        }
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        await Login(client, "admin@example.test", password);
        var root = $"/api/communities/{community}/statements";

        var list = await client.GetFromJsonAsync<JsonElement>(root);
        Assert.All(list.GetProperty("items").EnumerateArray(), item => Assert.True(item.GetProperty("canDelete").GetBoolean()));

        Assert.Equal(HttpStatusCode.BadRequest, (await Delete(client, $"{root}/{pending}", csrf: false)).StatusCode);
        using var denied = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") }); await Login(denied, "member@example.test", password);
        Assert.Equal(HttpStatusCode.NotFound, (await Delete(denied, $"{root}/{pending}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Delete(client, $"/api/communities/{other}/statements/{pending}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"{root}/{pending}")).StatusCode);

        var ignored = await Post(client, $"{root}/{reviewed}/rows/{reviewedRow}/review", new { version = 1, action = "Ignore" });
        ignored.EnsureSuccessStatusCode();
        Assert.False((await client.GetFromJsonAsync<JsonElement>($"{root}/{reviewed}")).GetProperty("canDelete").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await Delete(client, $"{root}/{reviewed}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"{root}/{reviewed}")).StatusCode);

        var deleted = await Delete(client, $"{root}/{pending}");
        deleted.EnsureSuccessStatusCode();
        Assert.Equal(1, (await deleted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("rowCount").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{root}/{pending}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Delete(client, $"{root}/{pending}")).StatusCode);

        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using (var audit = new NpgsqlCommand("SELECT count(*) FROM statement_batch_deletions WHERE community=@c AND batch=@b AND deleted_by=@u AND row_count=1", connection))
        {
            audit.Parameters.AddWithValue("c", community); audit.Parameters.AddWithValue("b", pending); audit.Parameters.AddWithValue("u", admin);
            Assert.Equal(1L, await audit.ExecuteScalarAsync());
        }
        await using (var tamper = new NpgsqlCommand("DELETE FROM statement_batch_deletions", connection))
            await Assert.ThrowsAsync<PostgresException>(() => tamper.ExecuteNonQueryAsync());
        await using (var remaining = new NpgsqlCommand("SELECT count(*) FROM \"StatementBatches\" WHERE \"Id\"=@b", connection))
        {
            remaining.Parameters.AddWithValue("b", reviewed);
            Assert.Equal(1L, await remaining.ExecuteScalarAsync());
        }
    }

    [PostgresFact]
    public async Task DeletionAlsoRemovesTheReviewHintsOfTheDeletedRows()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        var community = Guid.NewGuid(); var admin = Guid.NewGuid(); var account = Guid.NewGuid();
        await using var scope = new ServiceCollection().AddDbContext<CommunityDbContext>(o => o.UseNpgsql(fixture.ConnectionString)).BuildServiceProvider();
        await using var created = scope.CreateAsyncScope();
        var db = created.ServiceProvider.GetRequiredService<CommunityDbContext>();
        db.Users.Add(new ApplicationUser { Id = admin, UserName = "admin@example.test", Email = "admin@example.test" });
        db.Communities.Add(new Community(community, "A", "UTC"));
        db.CommunityMemberships.Add(MembershipFixtures.Create(db, community, admin, true));
        var bank = new BankAccount(community, account, "Fictici", admin, DateTimeOffset.UtcNow);
        db.BankAccounts.Add(bank);
        await db.SaveChangesAsync();
        var credit = await CollectionFixtures.ImportAsync(db, bank, "10.00");

        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var reference = new NpgsqlCommand("""
            INSERT INTO statement_review_hints (community, source_row, label, guidance, individual) VALUES (@c, @r, 'Fictici', 'Fictici', false)
            """, connection);
        reference.Parameters.AddWithValue("c", community); reference.Parameters.AddWithValue("r", credit.Row);
        Assert.Equal(1, await reference.ExecuteNonQueryAsync());

        var result = await new StatementRepository(db).DeleteAsync(community, credit.Batch, admin, DateTimeOffset.UtcNow, default);
        Assert.Equal(FinancialWriteStatus.Written, result.Status);
        Assert.Empty(await db.StatementRows.Where(r => r.BatchId == credit.Batch).ToListAsync());
        await using var hints = new NpgsqlCommand("SELECT count(*) FROM statement_review_hints", connection);
        Assert.Equal(0L, await hints.ExecuteScalarAsync());
    }

    private static async Task<HttpResponseMessage> Delete(HttpClient client, string url, bool csrf = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, url);
        if (csrf) await Csrf(client, request);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> Post(HttpClient client, string url, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        await Csrf(client, request);
        return await client.SendAsync(request);
    }

    private static async Task Csrf(HttpClient client, HttpRequestMessage request)
    {
        var data = await client.GetFromJsonAsync<JsonElement>("/api/session/csrf"); request.Headers.Add("X-CSRF-TOKEN", data.GetProperty("token").GetString());
    }

    private static async Task Login(HttpClient client, string email, string password)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/session/login") { Content = JsonContent.Create(new { email, password }) };
        await Csrf(client, request); (await client.SendAsync(request)).EnsureSuccessStatusCode();
    }
}
