using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
namespace ComunitApp.Api.Tests;

public sealed class FinanceHttpTests
{
    [PostgresFact]
    public async Task HttpFlowRequiresCsrfEurAdministrationAndExplicitReview()
    {
        await using var fixture = await ContractDatabase.CreateAsync(); using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString));
        var community = Guid.NewGuid(); var other = Guid.NewGuid(); var category = Guid.NewGuid(); var admin = Guid.NewGuid(); var member = Guid.NewGuid(); const string password = "Fictional-test!123";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (var pair in new[] { (admin, "admin@example.test"), (member, "member@example.test") }) Assert.True((await users.CreateAsync(new ApplicationUser { Id = pair.Item1, UserName = pair.Item2, Email = pair.Item2, EmailConfirmed = true }, password)).Succeeded);
            var db = scope.ServiceProvider.GetRequiredService<CommunityDbContext>(); db.Communities.AddRange(new Community(community, "A", "UTC"), new Community(other, "B", "UTC")); db.CommunityMemberships.AddRange(MembershipFixtures.Create(db, community, admin, true), MembershipFixtures.Create(db, community, member)); db.ExpenseCategories.Add(new ExpenseCategory(community, category, "Aigua", null)); await db.SaveChangesAsync();
        }
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") }); await SignIn(client, "admin@example.test", password);
        var root = $"/api/communities/{community}"; var input = new { requestId = Guid.NewGuid(), categoryId = category, date = "2026-12-07", description = "Fictional manual expense", amount = "12.30", currency = "EUR" };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(root + "/expenses", input)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, root + "/expenses", input with { currency = "USD" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, root + "/expenses", input with { amount = "12.301" })).StatusCode);
        var expenseResponse = await Post(client, root + "/expenses", input); expenseResponse.EnsureSuccessStatusCode(); var expense = (await expenseResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await Post(client, root + "/expenses", input)).EnsureSuccessStatusCode(); Assert.Equal(1, (await client.GetFromJsonAsync<JsonElement>(root + "/expenses")).GetProperty("items").GetArrayLength());
        var closingPath = root + "/financial-years/2025-01-01/close";
        var close = new { requestId = Guid.NewGuid(), fingerprint = new string('A', 64), agreement = "Acta", coverageConfirmed = true };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(closingPath, close)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post(client, closingPath, close)).StatusCode);
        var indicators = await client.GetAsync(root + "/financial-indicators");
        Assert.Equal(HttpStatusCode.NotFound, indicators.StatusCode); Assert.True(indicators.Headers.CacheControl?.NoStore);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/communities/{other}/financial-indicators?start=2025-01-01")).StatusCode);
        var rowsPath = $"{root}/financial-indicators/rows?account={Guid.NewGuid()}&start=2025-01-01";
        var indicatorRows = await client.GetAsync(rowsPath + "&kind=pending");
        Assert.Equal(HttpStatusCode.NotFound, indicatorRows.StatusCode); Assert.True(indicatorRows.Headers.CacheControl?.NoStore);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(rowsPath + "&kind=everything")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(rowsPath + "&kind=duplicates&pageSize=101")).StatusCode);
        var reportPath = root + "/expense-report?from=2026-12-07&to=2026-12-07&search=Fictional&pageSize=1";
        var report = await client.GetFromJsonAsync<JsonElement>(reportPath);
        var filtered = await client.GetFromJsonAsync<JsonElement>(reportPath + $"&categoryId={category}");
        Assert.Equal("12.30", filtered.GetProperty("total").GetString());
        var empty = await client.GetFromJsonAsync<JsonElement>(reportPath + $"&categoryId={Guid.NewGuid()}");
        Assert.Equal(0, empty.GetProperty("count").GetInt64());
        Assert.Empty(empty.GetProperty("categories").EnumerateArray());
        Assert.Equal("12.30", report.GetProperty("total").GetString()); Assert.Equal(1, report.GetProperty("count").GetInt64());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(root + "/expense-report?from=2026-12-08&to=2026-12-07")).StatusCode);
        var exported = await client.GetAsync(root + "/expense-report/export?from=2026-12-07&to=2026-12-07&search=Fictional");
        exported.EnsureSuccessStatusCode(); Assert.Equal("text/csv", exported.Content.Headers.ContentType!.MediaType);
        Assert.Contains("comunitapp-despeses.csv", exported.Content.Headers.ContentDisposition!.ToString());
        Assert.True(exported.Headers.CacheControl!.NoStore); Assert.Contains("12,30", await exported.Content.ReadAsStringAsync());
        var accountResponse = await Post(client, root + "/bank-accounts", new { requestId = Guid.NewGuid(), name = "Compte fictici", currency = "EUR" }); accountResponse.EnsureSuccessStatusCode(); var account = (await accountResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var profilesRoot = root + $"/bank-accounts/{account}/statement-profiles";
        var profileInput = new { requestId = Guid.NewGuid(), name = "Format mensual", mapping = new ComunitApp.Application.Banking.StatementMapping(';', "dd/MM/yyyy", ',', 0, 1, 2) };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(profilesRoot, profileInput)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, profilesRoot, profileInput with { mapping = profileInput.mapping with { CurrencyColumn = 2 } })).StatusCode);
        var savedProfile = await Post(client, profilesRoot, profileInput); savedProfile.EnsureSuccessStatusCode();
        var saved = await savedProfile.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(profileInput.requestId, saved.GetProperty("id").GetGuid());
        Assert.Equal("EUR", saved.GetProperty("currency").GetString());
        Assert.Equal(1, saved.GetProperty("formatVersion").GetInt32());
        (await Post(client, profilesRoot, profileInput)).EnsureSuccessStatusCode();
        Assert.Equal(1, (await client.GetFromJsonAsync<JsonElement>(profilesRoot + "?pageSize=1")).GetProperty("items").GetArrayLength());
        Assert.Equal(HttpStatusCode.Conflict, (await Post(client, profilesRoot, profileInput with { name = "Changed request" })).StatusCode);
        var withTitles = profileInput with { requestId = Guid.NewGuid(), name = "Títols", mapping = profileInput.mapping with { SkipRows = 3 } };
        (await Post(client, profilesRoot, withTitles)).EnsureSuccessStatusCode();
        var titles = await client.GetFromJsonAsync<JsonElement>(profilesRoot + "/" + withTitles.requestId);
        Assert.Equal(2, titles.GetProperty("formatVersion").GetInt32());
        Assert.Equal(3, titles.GetProperty("mapping").GetProperty("skipRows").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, (await Post(client, profilesRoot, withTitles with { mapping = profileInput.mapping })).StatusCode);
        var profile = await client.GetFromJsonAsync<JsonElement>(profilesRoot + "/" + profileInput.requestId);
        Assert.Equal(2, profile.GetProperty("mapping").GetProperty("amountColumn").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/communities/{other}/bank-accounts/{account}/statement-profiles/{profileInput.requestId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post(client, root + $"/bank-accounts/{Guid.NewGuid()}/statement-profiles", profileInput)).StatusCode);
        async Task<JsonElement> Upload() { using var content = new MultipartFormDataContent(); content.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("Date;Concept;Amount\n08/12/2026;Aigua;-12,30\n09/12/2026;Transfer;12,30\n09/12/2026;Transfer;12,30\n")), "file", "fictional.csv"); content.Add(new StringContent("EUR"), "currency"); content.Add(new StringContent("true"), "currencyConfirmed"); content.Add(new StringContent("{\"delimiter\":\";\",\"dateFormat\":\"dd/MM/yyyy\",\"decimalSeparator\":\",\",\"dateColumn\":0,\"descriptionColumn\":1,\"amountColumn\":2}"), "mapping"); using var request = new HttpRequestMessage(HttpMethod.Post, root + $"/bank-accounts/{account}/statements") { Content = content }; await Csrf(client, request); var response = await client.SendAsync(request); response.EnsureSuccessStatusCode(); return await response.Content.ReadFromJsonAsync<JsonElement>(); }
        var upload = await Upload(); var batch = upload.GetProperty("batchId").GetGuid(); var again = await Upload(); Assert.True(again.GetProperty("existing").GetBoolean()); Assert.Equal(batch, again.GetProperty("batchId").GetGuid());
        Assert.Equal(1, (await client.GetFromJsonAsync<JsonElement>(root + "/expenses")).GetProperty("items").GetArrayLength());
        var rows = await client.GetFromJsonAsync<JsonElement>(root + $"/statements/{batch}/rows"); var row = rows.GetProperty("items")[0]; Assert.True(row.GetProperty("possibleMatch").GetBoolean()); var rowId = row.GetProperty("id").GetGuid();
        var income = rows.GetProperty("items")[1];
        var groups = root + $"/bank-accounts/{account}/statement-groups";
        var proposed = (await client.GetFromJsonAsync<JsonElement>(groups)).GetProperty("items");
        Assert.Equal(3, proposed.GetArrayLength());
        Assert.All(proposed.EnumerateArray(), item => Assert.False(item.GetProperty("canGroup").GetBoolean()));
        var groupRequest = new { requestId = Guid.NewGuid(), categoryId = category, rows = new[] { new { id = rowId, version = 1 } } };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(groups, groupRequest)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(client, groups, groupRequest)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/communities/{other}/bank-accounts/{account}/statement-groups")).StatusCode);
        Assert.True(income.GetProperty("canMatchReceipts").GetBoolean());
        Assert.False(row.GetProperty("canMatchReceipts").GetBoolean());
        var creditPath = root + $"/statements/{batch}/rows/{income.GetProperty("id").GetGuid()}";
        var detail = await client.GetFromJsonAsync<JsonElement>(creditPath);
        Assert.True(detail.GetProperty("possibleMatch").GetBoolean());
        Assert.Equal(1, detail.GetProperty("similarRows").GetArrayLength());
        var debitPath = root + $"/statements/{batch}/rows/{rowId}/returns";
        var bankReturn = new { requestId = Guid.NewGuid(), allocation = Guid.NewGuid(), reason = "Retorn" };
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(debitPath)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(debitPath, bankReturn)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, debitPath, bankReturn with { reason = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(client, debitPath, bankReturn)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(creditPath + "/returns")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(root + "/outstanding-receipts?page=0")).StatusCode);
        var register = await client.GetAsync(root + "/receipts");
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        Assert.True(register.Headers.CacheControl!.NoStore);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(root + "/receipts?sortBy=unknown")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(root + "/receipts/export?kind=Assessment")).StatusCode);
        var exportPath = root + "/outstanding-receipts/export";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(exportPath + "?search=" + new string('a', 101))).StatusCode);
        var export = await client.GetAsync(exportPath);
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.True(export.Headers.CacheControl!.NoStore);
        Assert.Equal("text/csv", export.Content.Headers.ContentType!.MediaType);
        Assert.Contains("Pendent (EUR)", await export.Content.ReadAsStringAsync());
        var allocationPath = creditPath + "/collections";
        var line = new { id = Guid.NewGuid(), propertyId = Guid.NewGuid(), kind = "Ordinary", version = 1, amount = "0.01", remaining = "0.01" };
        var allocation = new { requestId = Guid.NewGuid(), revision = 0, lines = new[] { line } };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(allocationPath, allocation)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, allocationPath, allocation with { lines = new[] { line, line } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, allocationPath, allocation with { lines = new[] { line with { amount = "0.001" } } })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(client, allocationPath, allocation)).StatusCode);
        var reversalPath = allocationPath + $"/{Guid.NewGuid()}/reversals";
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, reversalPath, new { reason = " " })).StatusCode);
        var matches = creditPath + "/collections/candidates";
        Assert.Equal(0, (await client.GetFromJsonAsync<JsonElement>(matches)).GetProperty("items").GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(matches + "?page=0")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync(root + $"/statements/{batch}/rows/{rowId}/collections/candidates")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(client, root + $"/statements/{batch}/rows/{rowId}/review", new { version = 1, action = "Create", categoryId = category, acknowledgePossibleDuplicate = false })).StatusCode);
        var linked = await Post(client, root + $"/statements/{batch}/rows/{rowId}/review", new { version = 1, action = "Link", expenseId = expense }); linked.EnsureSuccessStatusCode(); Assert.Equal("Linked", (await linked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        Assert.Equal(1, (await client.GetFromJsonAsync<JsonElement>(root + "/expenses")).GetProperty("items").GetArrayLength());
        using var denied = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") }); await SignIn(denied, "member@example.test", password); Assert.Equal(HttpStatusCode.NotFound, (await denied.GetAsync(reportPath)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await denied.GetAsync(groups)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CommunityDbContext>();
            await new ComunitApp.Infrastructure.Services.BudgetRepository(db).SaveAsync(community, new(2026, 1, 1),
                new(new(2026, 12, 31), 0, null, [new(category, "100.00")]), admin, default);
        }
        var yearExport = root + "/financial-years/2026-01-01/export";
        var exportedYear = await client.GetAsync(yearExport);
        exportedYear.EnsureSuccessStatusCode();
        Assert.Equal("application/zip", exportedYear.Content.Headers.ContentType!.MediaType);
        Assert.Contains("comunitapp-exercici-2026-01-01-provisional.zip", exportedYear.Content.Headers.ContentDisposition!.ToString());
        Assert.True(exportedYear.Headers.CacheControl!.NoStore);
        Assert.Contains("nosniff", exportedYear.Headers.GetValues("X-Content-Type-Options"));
        var yearFiles = CsvZip.Read(await exportedYear.Content.ReadAsByteArrayAsync());
        Assert.Contains(yearFiles["despeses.csv"], r => r[5] == "12,30");
        foreach (var (reader, refusedPath) in new[] { (denied, yearExport), (client, $"/api/communities/{other}/financial-years/2026-01-01/export"),
            (client, root + "/financial-years/2024-01-01/export") })
        {
            var refused = await reader.GetAsync(refusedPath);
            Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
            Assert.True(refused.Headers.CacheControl?.NoStore);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await Post(denied, groups, groupRequest)).StatusCode);
        var payments = root + $"/statements/{batch}/rows/{rowId}/expense-payments";
        var paymentLine = new { expense, amount = "12.30", remaining = "12.30" };
        var payment = new { requestId = Guid.NewGuid(), revision = 0, lines = new[] { paymentLine }, acknowledgeDuplicate = false };
        Assert.Equal(HttpStatusCode.NotFound, (await denied.GetAsync(payments)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post(denied, payments, payment)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(payments, payment)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, payments, payment with { lines = new[] { paymentLine, paymentLine } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, payments, payment with { lines = new[] { paymentLine with { amount = "0.001" } } })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(client, payments, payment with { lines = new[] { paymentLine with { expense = Guid.NewGuid() } } })).StatusCode);
        (await Post(client, payments, payment)).EnsureSuccessStatusCode();
        (await Post(client, payments, payment)).EnsureSuccessStatusCode();
        var history = (await client.GetFromJsonAsync<JsonElement>(payments)).GetProperty("history");
        Assert.Equal(1, history.GetArrayLength());
        var undo = payments + "/" + history[0].GetProperty("id").GetGuid() + "/reversals";
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, undo, new { reason = " " })).StatusCode);
        (await Post(client, undo, new { reason = "Correcció" })).EnsureSuccessStatusCode();
        Assert.Equal("12.30", (await client.GetFromJsonAsync<JsonElement>(payments)).GetProperty("available").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await Post(denied, allocationPath, allocation)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post(denied, reversalPath, new { reason = "Error" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await denied.GetAsync(root + "/receipts/export")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await denied.GetAsync(exportPath)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await denied.GetAsync(root + "/outstanding-receipts")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post(denied, debitPath, bankReturn)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await denied.GetAsync(matches)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await denied.GetAsync(root + "/expense-report/export")).StatusCode);
        var cancel = new { requestId = Guid.NewGuid(), action = "Cancel", reason = "Duplicada" };
        var corrections = root + $"/expenses/{expense}/corrections";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(corrections, cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post(denied, corrections, cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await denied.GetAsync(root + "/expenses/corrections")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(client, corrections, cancel)).StatusCode);
        var extra = input with { requestId = Guid.NewGuid(), description = "Duplicada" };
        (await Post(client, root + "/expenses", extra)).EnsureSuccessStatusCode();
        var path = root + $"/expenses/{extra.requestId}/corrections";
        (await Post(client, path, cancel)).EnsureSuccessStatusCode();
        (await Post(client, path, cancel)).EnsureSuccessStatusCode();
        Assert.Single((await client.GetFromJsonAsync<JsonElement>(root + "/expenses/corrections")).GetProperty("items").EnumerateArray());
        Assert.DoesNotContain("Duplicada", await client.GetStringAsync(root + "/expense-report/export"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/communities/{other}/expense-report")).StatusCode);
 Assert.Equal(HttpStatusCode.NotFound, (await denied.GetAsync(profilesRoot)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await denied.GetAsync(profilesRoot + "/" + profileInput.requestId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post(denied, profilesRoot, profileInput)).StatusCode);
 Assert.Equal(HttpStatusCode.NotFound, (await denied.GetAsync(root + "/expenses")).StatusCode); Assert.Equal(HttpStatusCode.NotFound, (await denied.GetAsync(root + $"/statements/{batch}/rows")).StatusCode); Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/communities/{other}/statements/{batch}")).StatusCode);
    }
    private static async Task Csrf(HttpClient client, HttpRequestMessage request) { var data = await client.GetFromJsonAsync<JsonElement>("/api/session/csrf"); request.Headers.Add("X-CSRF-TOKEN", data.GetProperty("token").GetString()); }
    private static async Task<HttpResponseMessage> Post(HttpClient client, string path, object body) { using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) }; await Csrf(client, request); return await client.SendAsync(request); }
    private static async Task SignIn(HttpClient client, string email, string password) => (await Post(client, "/api/session/login", new { email, password })).EnsureSuccessStatusCode();
}
