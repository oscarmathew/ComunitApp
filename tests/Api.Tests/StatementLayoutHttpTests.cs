using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static ComunitApp.Api.Tests.XlsxFixture;

namespace ComunitApp.Api.Tests;

public sealed class StatementLayoutHttpTests
{
    [PostgresFact]
    public async Task LayoutSuggestionReadsCsvAndXlsxWithoutStoringAnythingAndKeepsScope()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString));
        var community = Guid.NewGuid(); var other = Guid.NewGuid(); var admin = Guid.NewGuid(); var member = Guid.NewGuid(); var account = Guid.NewGuid();
        const string password = "Fictional-test!123";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (var (id, email) in new[] { (admin, "admin@example.test"), (member, "member@example.test") })
                Assert.True((await users.CreateAsync(new ApplicationUser { Id = id, UserName = email, Email = email, EmailConfirmed = true }, password)).Succeeded);
            var db = scope.ServiceProvider.GetRequiredService<CommunityDbContext>();
            db.Communities.AddRange(new Community(community, "A", "UTC"), new Community(other, "B", "UTC"));
            db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, admin, true), MembershipFixtures.Create(db, community, member));
            db.BankAccounts.Add(new BankAccount(community, account, "Fictici", admin, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        await Login(client, "admin@example.test", password);
        var url = $"/api/communities/{community}/bank-accounts/{account}/statement-layout";
        var csv = Encoding.UTF8.GetBytes("Extracte\nData;Concepte;Import\n02/01/2025;Quota;-10,00\n03/01/2025;Rebut;-20,00\n");
        var xlsx = Create(Row(1, Cell("A1", "Data"), Cell("B1", "Concepte"), Cell("C1", "Import")) +
            Row(2, Cell("A2", "08/12/2026"), Cell("B2", "Quota"), Cell("C2", "-12.30", null)));

        async Task<HttpResponseMessage> Send(HttpClient http, string target, byte[] body, string name, string? sheet = null, bool csrf = true)
        {
            var content = new MultipartFormDataContent { { new ByteArrayContent(body), "file", name } };
            if (sheet is not null) content.Add(new StringContent(sheet), "sheetId");
            using var request = new HttpRequestMessage(HttpMethod.Post, target) { Content = content };
            if (csrf) await Csrf(http, request);
            return await http.SendAsync(request);
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, url, csv, "extracte.csv", csrf: false)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, url, csv, "extracte.xls")).StatusCode);

        var fromCsv = await Send(client, url, csv, "extracte.csv"); fromCsv.EnsureSuccessStatusCode();
        var suggestion = await fromCsv.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("high", suggestion.GetProperty("confidence").GetString());
        Assert.Equal(1, suggestion.GetProperty("mapping").GetProperty("skipRows").GetInt32());

        var fromXlsx = await Send(client, url, xlsx, "extracte.xlsx", "1"); fromXlsx.EnsureSuccessStatusCode();
        Assert.Equal("dd/MM/yyyy", (await fromXlsx.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("mapping").GetProperty("dateFormat").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, url, xlsx, "extracte.xlsx", "9")).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
            Assert.Empty(scope.ServiceProvider.GetRequiredService<CommunityDbContext>().StatementBatches);

        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, $"/api/communities/{other}/bank-accounts/{account}/statement-layout", csv, "extracte.csv")).StatusCode);
        using var denied = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") }); await Login(denied, "member@example.test", password);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(denied, url, csv, "extracte.csv")).StatusCode);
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
