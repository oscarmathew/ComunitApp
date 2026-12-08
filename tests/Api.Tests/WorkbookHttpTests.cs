using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static ComunitApp.Api.Tests.XlsxFixture;

namespace ComunitApp.Api.Tests;

public sealed class WorkbookHttpTests
{
    [PostgresFact]
    public async Task WorkbookInspectionAndExplicitSheetUploadPreserveReviewIdempotencyAndScope()
    {
        await using var fixture = await ContractDatabase.CreateAsync();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString));
        var community = Guid.NewGuid(); var other = Guid.NewGuid(); var admin = Guid.NewGuid(); var member = Guid.NewGuid(); var account = Guid.NewGuid(); var category = Guid.NewGuid();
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
            db.ExpenseCategories.Add(new ExpenseCategory(community, category, "Aigua", null)); await db.SaveChangesAsync();
        }
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        await Login(client, "admin@example.test", password);
        var root = $"/api/communities/{community}/bank-accounts/{account}";
        var bytes = Create(Header + Row(2, Cell("A2", "08/12/2026"), Cell("B2", "Servei"), Cell("C2", "-12.30", null), Cell("E2", "EUR")) +
            Row(3, Cell("A3", "08/12/2026"), Cell("B3", "Formula"), "<c r=\"C3\"><f>1+2</f><v>-99</v></c>", Cell("E3", "EUR")), Header + Row(2, Cell("A2", "08/12/2026"), Cell("B2", "Altre"), Cell("C2", "-21.30", null), Cell("E2", "EUR")));
        async Task<HttpResponseMessage> Send(HttpClient http, string url, string? sheet = null, bool csrf = true, string name = "fictional.xlsx", byte[]? body = null)
        {
            var content = new MultipartFormDataContent(); content.Add(new ByteArrayContent(body ?? bytes), "file", name);
            if (sheet is not null)
            {
                content.Add(new StringContent(sheet), "sheetId"); content.Add(new StringContent("EUR"), "currency"); content.Add(new StringContent("true"), "currencyConfirmed");
                content.Add(new StringContent(JsonSerializer.Serialize(new ComunitApp.Application.Banking.StatementMapping(';', "dd/MM/yyyy", ',', 0, 1, 2, ReferenceColumn: 3, CurrencyColumn: 4), new JsonSerializerOptions(JsonSerializerDefaults.Web))), "mapping");
            }
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
            if (csrf) await Csrf(http, request);
            return await http.SendAsync(request);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, root + "/statement-workbook", csrf: false)).StatusCode);
        var inspected = await Send(client, root + "/statement-workbook"); inspected.EnsureSuccessStatusCode();
        Assert.Equal(2, (await inspected.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sheets").GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, root + "/statement-workbook", name: "fictional.xls")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, root + "/statement-workbook", body: "csv;renamed"u8.ToArray())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, root + "/statements", "999")).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope()) Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<CommunityDbContext>().StatementBatches.CountAsync());
        var uploaded = await Send(client, root + "/statements", "1"); uploaded.EnsureSuccessStatusCode(); var batch = (await uploaded.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("batchId").GetGuid();
        var replay = await Send(client, root + "/statements", "1"); replay.EnsureSuccessStatusCode(); var repeated = await replay.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(batch, repeated.GetProperty("batchId").GetGuid()); Assert.True(repeated.GetProperty("existing").GetBoolean());
        (await Send(client, root + "/statements", "2")).EnsureSuccessStatusCode();
        var rows = await client.GetFromJsonAsync<JsonElement>($"/api/communities/{community}/statements/{batch}/rows");
        var valid = rows.GetProperty("items")[0]; var formula = rows.GetProperty("items")[1]; Assert.Equal("-12.3", valid.GetProperty("amount").GetString());
        Assert.Contains(formula.GetProperty("errors").EnumerateArray(), error => error.GetString() == "statement.cell.formula");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CommunityDbContext>(); Assert.Equal(0, await db.Expenses.CountAsync()); Assert.Equal(2, await db.StatementBatches.CountAsync());
        }
        using var review = new HttpRequestMessage(HttpMethod.Post, $"/api/communities/{community}/statements/{batch}/rows/{valid.GetProperty("id").GetGuid()}/review")
        { Content = JsonContent.Create(new { version = 1, action = "Create", categoryId = category, acknowledgePossibleDuplicate = true }) };
        await Csrf(client, review); (await client.SendAsync(review)).EnsureSuccessStatusCode();
        var finalReplay = await Send(client, root + "/statements", "1"); Assert.True((await finalReplay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("existing").GetBoolean());
        await using (var scope = factory.Services.CreateAsyncScope()) Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<CommunityDbContext>().Expenses.CountAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, $"/api/communities/{other}/bank-accounts/{account}/statement-workbook")).StatusCode);
        using var denied = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") }); await Login(denied, "member@example.test", password);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(denied, root + "/statement-workbook")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(denied, root + "/statements", "1")).StatusCode);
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
