using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class PostgresSessionTests
{
    internal const string ConnectionVariable = "COMUNITAPP_TEST_POSTGRES";

    [PostgresFact]
    public async Task AdministrationAndInvitationsRespectCommunityBoundaries()
    {
        const string password = "Test-password!428";
        var connectionString = Environment.GetEnvironmentVariable(ConnectionVariable)!;
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseSetting("ConnectionStrings:Postgres", connectionString));

        var communities = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var invitationPeople = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var propertyIds = new Guid[communities.Length];
        var personIds = new Guid[communities.Length];
        var emails = communities.Select(id => $"{id:N}@example.test").ToArray();
        var globalEmail = $"{Guid.NewGuid():N}@example.test";
        var invitedEmail = $"{Guid.NewGuid():N}@example.test";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<CommunityDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await database.Database.MigrateAsync();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            const string globalRole = "GlobalAdministrator";
            if (!await roles.RoleExistsAsync(globalRole))
                Assert.True((await roles.CreateAsync(new IdentityRole<Guid>(globalRole))).Succeeded);

            var global = new ApplicationUser
            {
                Id = Guid.NewGuid(), UserName = globalEmail, Email = globalEmail, EmailConfirmed = true,
            };
            Assert.True((await users.CreateAsync(global, password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(global, globalRole)).Succeeded);
            for (var index = 0; index < communities.Length; index++)
            {
                var user = new ApplicationUser
                {
                    Id = Guid.NewGuid(), UserName = emails[index], Email = emails[index], EmailConfirmed = true,
                };
                var created = await users.CreateAsync(user, password);
                Assert.True(created.Succeeded);
                database.Communities.Add(new Community(communities[index], $"Example {index}", "Europe/Madrid"));
                database.CommunityMemberships.Add(MembershipFixtures.Create(database, communities[index], user.Id, true));
                database.People.Add(new ComunitApp.Domain.People.Person(communities[index], invitationPeople[index], "Invited fixture", null));
            }

            await database.SaveChangesAsync();
        }

        for (var index = 0; index < communities.Length; index++)
        {
            using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
            await SignInAsync(client, emails[index], password);

            var rows = await client.GetFromJsonAsync<JsonElement[]>("/api/session/communities");
            Assert.Equal(communities[index], Assert.Single(rows!).GetProperty("id").GetGuid());

            var scopedWindow = await client.GetFromJsonAsync<JsonElement>("/api/session/communities?window=true&pageSize=1&sortBy=name&descending=true");
            Assert.Equal(communities[index], Assert.Single(scopedWindow.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
            Assert.False(scopedWindow.GetProperty("hasNext").GetBoolean());
            using var invalidCommunitySort = await client.GetAsync("/api/session/communities?window=true&sortBy=unknown");
            Assert.Equal(HttpStatusCode.BadRequest, invalidCommunitySort.StatusCode);
            using var ownDetails = await client.GetAsync($"/api/communities/{communities[index]}");
            Assert.Equal(HttpStatusCode.OK, ownDetails.StatusCode);
            using var otherDetails = await client.GetAsync($"/api/communities/{communities[1 - index]}");
            Assert.Equal(HttpStatusCode.NotFound, otherDetails.StatusCode);
            using var missingDetails = await client.GetAsync($"/api/communities/{Guid.NewGuid()}");
            Assert.Equal(HttpStatusCode.NotFound, missingDetails.StatusCode);

            var update = new { name = $"Updated {index}", timeZoneId = "Europe/Madrid" };
            using var ownUpdate = await SendWithCsrfAsync(client,
                $"/api/communities/{communities[index]}", update, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.NoContent, ownUpdate.StatusCode);
            using var staleCommunity = await SendWithCsrfAsync(client,
                $"/api/communities/{communities[index]}", update, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.Conflict, staleCommunity.StatusCode);
            var conflict = await staleCommunity.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("resource.conflict", conflict.GetProperty("code").GetString());
            using var otherUpdate = await SendWithCsrfAsync(client,
                $"/api/communities/{communities[1 - index]}", update, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.NotFound, otherUpdate.StatusCode);
            using var localCreate = await SendWithCsrfAsync(client, "/api/communities", update);
            Assert.Equal(HttpStatusCode.Forbidden, localCreate.StatusCode);

            // Every write action must still reject requests without CSRF after controller migration.
            var writes = new (HttpMethod Method, string Path, object Body)[]
            {
                (HttpMethod.Post, "/api/communities", new { name = "Example", timeZoneId = "Europe/Madrid" }),
                (HttpMethod.Put, $"/api/communities/{communities[index]}",
                    new { name = "Example", timeZoneId = "Europe/Madrid" }),
                (HttpMethod.Post, $"/api/communities/{communities[index]}/properties",
                    new { name = "Example", kind = "Residential" }),
                (HttpMethod.Put, $"/api/communities/{communities[index]}/properties/{Guid.NewGuid()}",
                    new { name = "Example", kind = "Residential" }),
                (HttpMethod.Post, $"/api/communities/{communities[index]}/invitations",
                    new { email = "person@example.test" }),
                (HttpMethod.Post, "/api/invitations/accept", new { token = new string('A', 64), password }),
                (HttpMethod.Post, $"/api/communities/{communities[index]}/properties/{Guid.NewGuid()}/ownerships",
                    new { personId = Guid.NewGuid(), validFrom = "2026-01-01" }),
                (HttpMethod.Put, $"/api/communities/{communities[index]}/properties/{Guid.NewGuid()}/ownerships/{Guid.NewGuid()}/end",
                    new { validTo = "2026-02-01", version = 1 }),
                (HttpMethod.Post, $"/api/communities/{communities[index]}/properties/{Guid.NewGuid()}/ownerships/{Guid.NewGuid()}/corrections",
                    new { personId = Guid.NewGuid(), validFrom = "2026-01-01", validTo = (string?)null, reason = "Correct entry", version = 1 }),
                (HttpMethod.Put, $"/api/communities/{communities[index]}/coefficient-policy", new { model = "Percentage", reason = "Setup", version = 0 }),
                (HttpMethod.Post, "/api/session/logout", new { }),
            };
            foreach (var write in writes)
            {
                using var requestWithoutCsrf = new HttpRequestMessage(write.Method, write.Path)
                {
                    Content = JsonContent.Create(write.Body),
                };
                using var deniedWrite = await client.SendAsync(requestWithoutCsrf);
                Assert.Equal(HttpStatusCode.BadRequest, deniedWrite.StatusCode);
            }

            var categoryPath = $"/api/communities/{communities[index]}/expense-categories";
            using var categoryNoCsrf = await client.PostAsJsonAsync(categoryPath, new { name = "Aigua", reason = "Setup" });
            Assert.Equal(HttpStatusCode.BadRequest, categoryNoCsrf.StatusCode);
            using var newCategory = await SendWithCsrfAsync(client, categoryPath, new { name = "Aigua", description = "Subministrament", reason = "Initial category" });
            Assert.Equal(HttpStatusCode.Created, newCategory.StatusCode);
            var category = await newCategory.Content.ReadFromJsonAsync<JsonElement>();
            var categoryId = category.GetProperty("id").GetGuid();
            using var duplicateCategory = await SendWithCsrfAsync(client, categoryPath, new { name = "aigua", reason = "Duplicate" });
            Assert.Equal(HttpStatusCode.BadRequest, duplicateCategory.StatusCode);
            using var categoryUpdateNoCsrf = await client.PutAsJsonAsync(categoryPath + "/" + categoryId, new { name = "Gas", reason = "Change", version = 1 });
            Assert.Equal(HttpStatusCode.BadRequest, categoryUpdateNoCsrf.StatusCode);
            using var categoryUpdate = await SendWithCsrfAsync(client, categoryPath + "/" + categoryId, new { name = "Aigua comunitària", description = "Consum", reason = "Rename category", version = 1 }, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.NoContent, categoryUpdate.StatusCode);
            using var categoryStale = await SendWithCsrfAsync(client, categoryPath + "/" + categoryId, new { name = "Gas", reason = "Stale", version = 1 }, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.Conflict, categoryStale.StatusCode);
            var categoryLog = await client.GetFromJsonAsync<JsonElement>(categoryPath + "/" + categoryId + "/history");
            Assert.Equal(2, categoryLog.GetProperty("items").GetArrayLength());
            Assert.Equal("Aigua", categoryLog.GetProperty("items")[1].GetProperty("name").GetString());
            var categoryPage = await client.GetFromJsonAsync<JsonElement>(categoryPath + "?pageSize=10&sortBy=name&descending=true&search=Aigua");
            Assert.Single(categoryPage.GetProperty("items").EnumerateArray()); Assert.False(categoryPage.GetProperty("hasNext").GetBoolean());
            using var crossCategory = await client.GetAsync($"/api/communities/{communities[1-index]}/expense-categories/{categoryId}");
            Assert.Equal(HttpStatusCode.NotFound, crossCategory.StatusCode);
            using var crossCategoryWrite = await SendWithCsrfAsync(client, $"/api/communities/{communities[1-index]}/expense-categories/{categoryId}", new { name = "Gas", reason = "Cross", version = 2 }, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.NotFound, crossCategoryWrite.StatusCode);
            var policyPath = $"/api/communities/{communities[index]}/coefficient-policy";
            var policy = await client.GetFromJsonAsync<JsonElement>(policyPath);
            Assert.Equal("Percentage", policy.GetProperty("model").GetString());
            Assert.Equal(0, policy.GetProperty("version").GetInt64());
            using var invalidPolicy = await SendWithCsrfAsync(client, policyPath, new { model = "Unknown", reason = "Invalid", version = 0 }, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.BadRequest, invalidPolicy.StatusCode);
            using var changedPolicy = await SendWithCsrfAsync(client, policyPath, new { model = "RelativeWeight", reason = "Community decision", version = 0 }, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.NoContent, changedPolicy.StatusCode);
            using var stalePolicy = await SendWithCsrfAsync(client, policyPath, new { model = "Percentage", reason = "Stale", version = 0 }, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.Conflict, stalePolicy.StatusCode);
            var policyLog = Assert.Single((await client.GetFromJsonAsync<JsonElement[]>(policyPath + "/history"))!);
            Assert.Equal("Community decision", policyLog.GetProperty("reason").GetString());
            using var foreignPolicy = await client.GetAsync($"/api/communities/{communities[1 - index]}/coefficient-policy");
            Assert.Equal(HttpStatusCode.NotFound, foreignPolicy.StatusCode);

            var propertyBody = new { name = "Example property", kind = "Residential" };
            var propertyPath = $"/api/communities/{communities[index]}/properties/";
            using var newProperty = await SendWithCsrfAsync(client, propertyPath, propertyBody);
            Assert.Equal(HttpStatusCode.Created, newProperty.StatusCode);
            var propertyRow = await newProperty.Content.ReadFromJsonAsync<JsonElement>();
            var propertyId = propertyRow.GetProperty("id").GetGuid();
            propertyIds[index] = propertyId;
            var coefficientPath = propertyPath + propertyId + "/coefficient";
            var coefficient = await client.GetFromJsonAsync<JsonElement>(coefficientPath);
            Assert.Equal(JsonValueKind.Null, coefficient.GetProperty("value").ValueKind);
            using var coefficientNoCsrf = await client.PutAsJsonAsync(coefficientPath, new { value = "12", reason = "Setup", version = 0, policyVersion = 1 });
            Assert.Equal(HttpStatusCode.BadRequest, coefficientNoCsrf.StatusCode);
            using var coefficientPrecision = await SendWithCsrfAsync(client, coefficientPath, new { value = "0.1234567", reason = "Precision", version = 0, policyVersion = 1 }, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.BadRequest, coefficientPrecision.StatusCode);
            using var coefficientChange = await SendWithCsrfAsync(client, coefficientPath, new { value = "12.123456", reason = "Initial value", version = 0, policyVersion = 1 }, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.NoContent, coefficientChange.StatusCode);
            Assert.Equal("12.123456", (await client.GetFromJsonAsync<JsonElement>(coefficientPath)).GetProperty("value").GetString());
            using var coefficientStale = await SendWithCsrfAsync(client, coefficientPath, new { value = "0", reason = "Stale", version = 0, policyVersion = 1 }, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.Conflict, coefficientStale.StatusCode);
            var coefficientLog = Assert.Single((await client.GetFromJsonAsync<JsonElement[]>(coefficientPath + "/history"))!);
            Assert.Equal("Initial value", coefficientLog.GetProperty("reason").GetString());
            var reviewPath = $"/api/communities/{communities[index]}/coefficient-review";
            var review = await client.GetFromJsonAsync<JsonElement>(reviewPath + "?pageSize=10&sortBy=value");
            Assert.Equal("12.123456", review.GetProperty("total").GetString());
            Assert.Equal("Valid", review.GetProperty("status").GetString());
            Assert.Equal(0, review.GetProperty("pendingCount").GetInt64());
            Assert.Single(review.GetProperty("properties").GetProperty("items").EnumerateArray());
            using var invalidReview = await client.GetAsync(reviewPath + "?sortBy=unknown");
            Assert.Equal(HttpStatusCode.BadRequest, invalidReview.StatusCode);
            using var foreignReview = await client.GetAsync($"/api/communities/{communities[1-index]}/coefficient-review");
            Assert.Equal(HttpStatusCode.NotFound, foreignReview.StatusCode);
            using var coefficientCross = await client.GetAsync($"/api/communities/{communities[1-index]}/properties/{propertyId}/coefficient");
            Assert.Equal(HttpStatusCode.NotFound, coefficientCross.StatusCode);
            var propertyWindow = await client.GetFromJsonAsync<JsonElement>(propertyPath + "?window=true&pageSize=10&sortBy=name&descending=true");
            Assert.False(propertyWindow.GetProperty("hasNext").GetBoolean());
            Assert.Single(propertyWindow.GetProperty("items").EnumerateArray());
            using var invalidSort = await client.GetAsync(propertyPath + "?window=true&sortBy=unknown");
            Assert.Equal(HttpStatusCode.BadRequest, invalidSort.StatusCode);

            using var ownProperty = await client.GetAsync(propertyPath + propertyId);
            Assert.Equal(HttpStatusCode.OK, ownProperty.StatusCode);
            var crossPath = $"/api/communities/{communities[1 - index]}/properties/";
            using var crossList = await client.GetAsync(crossPath);
            Assert.Equal(HttpStatusCode.NotFound, crossList.StatusCode);
            using var crossProperty = await client.GetAsync(crossPath + propertyId);
            Assert.Equal(HttpStatusCode.NotFound, crossProperty.StatusCode);
            using var crossWrite = await SendWithCsrfAsync(client, crossPath + propertyId,
                new { name = "Changed", kind = "Commercial" }, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.NotFound, crossWrite.StatusCode);
            using var updatedProperty = await SendWithCsrfAsync(client, propertyPath + propertyId,
                new { name = "Changed", kind = "Commercial" }, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.NoContent, updatedProperty.StatusCode);
            using var staleProperty = await SendWithCsrfAsync(client, propertyPath + propertyId,
                new { name = "Stale", kind = "Residential", version = 1 }, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.Conflict, staleProperty.StatusCode);
            using var badPage = await client.GetAsync(propertyPath + "?page=0");
            Assert.Equal(HttpStatusCode.BadRequest, badPage.StatusCode);
            var pageError = await badPage.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("validation.failed", pageError.GetProperty("code").GetString());
            using var invalidProperty = await SendWithCsrfAsync(client, propertyPath,
                new { name = "", kind = "Unknown" });
            Assert.Equal(HttpStatusCode.BadRequest, invalidProperty.StatusCode);
            using var createdPerson = await SendWithCsrfAsync(client, $"/api/communities/{communities[index]}/people",
                new { name = "Owner", email = (string?)null });
            Assert.Equal(HttpStatusCode.Created, createdPerson.StatusCode);
            var personId = (await createdPerson.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            personIds[index] = personId;
            var ownershipPath = propertyPath + propertyId + "/ownerships";
            var ownershipBody = new { personId, validFrom = "2026-01-01" };
            using var createdOwnership = await SendWithCsrfAsync(client, ownershipPath, ownershipBody);
            Assert.Equal(HttpStatusCode.Created, createdOwnership.StatusCode);
            var ownershipId = (await createdOwnership.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            using var duplicate = await SendWithCsrfAsync(client, ownershipPath, ownershipBody);
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
            var ownershipRows = await client.GetFromJsonAsync<JsonElement[]>(ownershipPath);
            Assert.Equal(ownershipId, Assert.Single(ownershipRows!).GetProperty("id").GetGuid());
            // Historical data may be registered after the current period without altering it.
            using var historical = await SendWithCsrfAsync(client, ownershipPath,
                new { personId, validFrom = "2020-01-01", validTo = "2025-12-31" });
            Assert.Equal(HttpStatusCode.Created, historical.StatusCode);
            var historicalId = (await historical.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            var historicalDetails = await client.GetFromJsonAsync<JsonElement>(ownershipPath + "/" + historicalId);
            Assert.Equal("2025-12-31", historicalDetails.GetProperty("validTo").GetString());
            Assert.Equal(historicalDetails.GetProperty("createdByUserId").GetGuid(), historicalDetails.GetProperty("endedByUserId").GetGuid());
            Assert.Equal(historicalDetails.GetProperty("createdAt").GetString(), historicalDetails.GetProperty("endedAt").GetString());
            using var invalidHistory = await SendWithCsrfAsync(client, ownershipPath,
                new { personId, validFrom = "2020-01-02", validTo = "2020-01-01" });
            Assert.Equal(HttpStatusCode.BadRequest, invalidHistory.StatusCode);
            using var overlappingHistory = await SendWithCsrfAsync(client, ownershipPath,
                new { personId, validFrom = "2019-01-01", validTo = "2020-01-01" });
            Assert.Equal(HttpStatusCode.Conflict, overlappingHistory.StatusCode);
            Assert.Equal(2, (await client.GetFromJsonAsync<JsonElement[]>(ownershipPath))!.Length);
            var correctionPath = ownershipPath + "/" + historicalId + "/corrections";
            var correctionInput = new { personId, validFrom = "2020-01-02", validTo = "2025-12-31", reason = "Correct start date", version = 1 };
            using var blankReason = await SendWithCsrfAsync(client, correctionPath, correctionInput with { reason = "  " });
            Assert.Equal(HttpStatusCode.BadRequest, blankReason.StatusCode);
            using var corrected = await SendWithCsrfAsync(client, correctionPath, correctionInput);
            Assert.Equal(HttpStatusCode.Created, corrected.StatusCode);
            var replacementId = (await corrected.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            var preserved = await client.GetFromJsonAsync<JsonElement>(ownershipPath + "/" + historicalId);
            Assert.True(preserved.GetProperty("isSuperseded").GetBoolean());
            Assert.Equal("2020-01-01", preserved.GetProperty("validFrom").GetString());
            using var duplicateCorrection = await SendWithCsrfAsync(client, correctionPath, correctionInput);
            Assert.Equal(HttpStatusCode.Conflict, duplicateCorrection.StatusCode);
            var correctionLog = Assert.Single((await client.GetFromJsonAsync<JsonElement[]>(ownershipPath + "/corrections"))!);
            Assert.Equal("Correct start date", correctionLog.GetProperty("reason").GetString());
            Assert.Equal(replacementId, correctionLog.GetProperty("replacementOwnershipId").GetGuid());
            using var crossCorrection = await SendWithCsrfAsync(client, crossPath + propertyId + "/ownerships/" + historicalId + "/corrections", correctionInput);
            Assert.Equal(HttpStatusCode.NotFound, crossCorrection.StatusCode);
            var personOwnershipPath = $"/api/communities/{communities[index]}/people/{personId}/ownerships";
            var personOwnerships = await client.GetFromJsonAsync<JsonElement[]>(personOwnershipPath);
            Assert.Equal(3, personOwnerships!.Length);
            Assert.Contains(personOwnerships, row => row.GetProperty("isSuperseded").GetBoolean());
            using var crossPersonOwnerships = await client.GetAsync($"/api/communities/{communities[1 - index]}/people/{personId}/ownerships");
            Assert.Equal(HttpStatusCode.NotFound, crossPersonOwnerships.StatusCode);
            using var invalidPersonPage = await client.GetAsync(personOwnershipPath + "?page=0");
            Assert.Equal(HttpStatusCode.BadRequest, invalidPersonPage.StatusCode);
            using var crossOwnership = await client.GetAsync(crossPath + propertyId + "/ownerships/" + ownershipId);
            Assert.Equal(HttpStatusCode.NotFound, crossOwnership.StatusCode);
            using var invalidEnd = await SendWithCsrfAsync(client, ownershipPath + "/" + ownershipId + "/end",
                new { validTo = "2025-12-31", version = 1 }, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.BadRequest, invalidEnd.StatusCode);
            using var endOwnership = await SendWithCsrfAsync(client, ownershipPath + "/" + ownershipId + "/end",
                new { validTo = "2026-06-30", version = 1 }, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.NoContent, endOwnership.StatusCode);
            using var repeatedEnd = await SendWithCsrfAsync(client, ownershipPath + "/" + ownershipId + "/end",
                new { validTo = "2026-07-01", version = 1 }, HttpMethod.Put);
            Assert.Equal(HttpStatusCode.Conflict, repeatedEnd.StatusCode);


            using var crossCommunity = await SendWithCsrfAsync(client,
                $"/api/communities/{communities[1 - index]}/invitations", new { personId = invitationPeople[index], email = invitedEmail });
            Assert.Equal(HttpStatusCode.Forbidden, crossCommunity.StatusCode);

            if (index == 0)
            {
                using var invitation = await SendWithCsrfAsync(client,
                    $"/api/communities/{communities[index]}/invitations", new { personId = invitationPeople[index], email = invitedEmail });
                Assert.Equal(HttpStatusCode.OK, invitation.StatusCode);
                var issued = await invitation.Content.ReadFromJsonAsync<JsonElement>();
                var token = issued.GetProperty("token").GetString();

                using var invited = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
                using var invalidPassword = await SendWithCsrfAsync(invited,
                    "/api/invitations/accept", new { token, password = "weak" });
                Assert.Equal(HttpStatusCode.BadRequest, invalidPassword.StatusCode);

                using var accepted = await SendWithCsrfAsync(invited,
                    "/api/invitations/accept", new { token, password });
                Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
                using var replayed = await SendWithCsrfAsync(invited,
                    "/api/invitations/accept", new { token, password });
                Assert.Equal(HttpStatusCode.NotFound, replayed.StatusCode);

                await SignInAsync(invited, invitedEmail, password);
                var invitedRows = await invited.GetFromJsonAsync<JsonElement[]>("/api/session/communities");
                Assert.Equal(communities[index], Assert.Single(invitedRows!).GetProperty("id").GetGuid());
                using var memberOwnership = await invited.GetAsync(ownershipPath);
                Assert.Equal(HttpStatusCode.NotFound, memberOwnership.StatusCode);
                using var memberCorrectionLog = await invited.GetAsync(ownershipPath + "/corrections");
                Assert.Equal(HttpStatusCode.NotFound, memberCorrectionLog.StatusCode);
                using var memberPersonHistory = await invited.GetAsync(personOwnershipPath);
                Assert.Equal(HttpStatusCode.NotFound, memberPersonHistory.StatusCode);
                using var memberCategories = await invited.GetAsync(categoryPath);
                Assert.Equal(HttpStatusCode.NotFound, memberCategories.StatusCode);
                using var memberCategoryWrite = await SendWithCsrfAsync(invited, categoryPath, new { name = "Denied", reason = "Denied" });
                Assert.Equal(HttpStatusCode.NotFound, memberCategoryWrite.StatusCode);
                using var memberReview = await invited.GetAsync(reviewPath);
                Assert.Equal(HttpStatusCode.NotFound, memberReview.StatusCode);
                using var memberCoefficient = await invited.GetAsync(coefficientPath);
                Assert.Equal(HttpStatusCode.NotFound, memberCoefficient.StatusCode);
                using var memberCoefficientWrite = await SendWithCsrfAsync(invited, coefficientPath, new { value = "0", reason = "Denied", version = 1, policyVersion = 1 }, HttpMethod.Put);
                Assert.Equal(HttpStatusCode.NotFound, memberCoefficientWrite.StatusCode);
                using var memberPolicy = await invited.GetAsync(policyPath);
                Assert.Equal(HttpStatusCode.NotFound, memberPolicy.StatusCode);
                using var memberCorrection = await SendWithCsrfAsync(invited, correctionPath, correctionInput);
                Assert.Equal(HttpStatusCode.NotFound, memberCorrection.StatusCode);
                using var memberInvitation = await SendWithCsrfAsync(invited,
                    $"/api/communities/{communities[index]}/invitations", new { email = emails[1] });
                Assert.Equal(HttpStatusCode.Forbidden, memberInvitation.StatusCode);
            }

            using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/session/logout");
            await AddCsrfTokenAsync(client, logout);
            using var signedOut = await client.SendAsync(logout);
            Assert.Equal(HttpStatusCode.NoContent, signedOut.StatusCode);
            using var denied = await client.GetAsync("/api/session/communities");
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        }
        using var globalClient = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        await SignInAsync(globalClient, globalEmail, password);
        var globalRows = await globalClient.GetFromJsonAsync<JsonElement[]>("/api/session/communities");
        foreach (var community in communities)
            Assert.Contains(globalRows!, row => row.GetProperty("id").GetGuid() == community);

        using var globalDetails = await globalClient.GetAsync($"/api/communities/{communities[0]}");
        Assert.Equal(HttpStatusCode.OK, globalDetails.StatusCode);
        using var globalOwnerships = await globalClient.GetAsync($"/api/communities/{communities[0]}/properties/{propertyIds[0]}/ownerships");
        Assert.Equal(HttpStatusCode.NotFound, globalOwnerships.StatusCode);
        using var globalCorrections = await globalClient.GetAsync($"/api/communities/{communities[0]}/properties/{propertyIds[0]}/ownerships/corrections");
        Assert.Equal(HttpStatusCode.NotFound, globalCorrections.StatusCode);
        using var globalPersonOwnerships = await globalClient.GetAsync($"/api/communities/{communities[0]}/people/{personIds[0]}/ownerships");
        Assert.Equal(HttpStatusCode.NotFound, globalPersonOwnerships.StatusCode);
        var globalCommunityWindow = await globalClient.GetFromJsonAsync<JsonElement>("/api/session/communities?window=true&pageSize=1&sortBy=name&descending=true");
        Assert.Single(globalCommunityWindow.GetProperty("items").EnumerateArray());
        Assert.True(globalCommunityWindow.GetProperty("hasNext").GetBoolean());
        using var globalCategories = await globalClient.GetAsync($"/api/communities/{communities[0]}/expense-categories");
        Assert.Equal(HttpStatusCode.NotFound, globalCategories.StatusCode);
        using var globalReview = await globalClient.GetAsync($"/api/communities/{communities[0]}/coefficient-review");
        Assert.Equal(HttpStatusCode.NotFound, globalReview.StatusCode);
        using var globalCoefficient = await globalClient.GetAsync($"/api/communities/{communities[0]}/properties/{propertyIds[0]}/coefficient");
        Assert.Equal(HttpStatusCode.NotFound, globalCoefficient.StatusCode);
        using var globalPolicy = await globalClient.GetAsync($"/api/communities/{communities[0]}/coefficient-policy");
        Assert.Equal(HttpStatusCode.NotFound, globalPolicy.StatusCode);

        using var createdCommunity = await SendWithCsrfAsync(globalClient, "/api/communities",
            new { name = "Created community", timeZoneId = "Europe/Madrid" });
        Assert.Equal(HttpStatusCode.Created, createdCommunity.StatusCode);
        using var invalidCommunity = await SendWithCsrfAsync(globalClient, "/api/communities",
            new { name = "Invalid", timeZoneId = "invalid/timezone" });
        Assert.Equal(HttpStatusCode.BadRequest, invalidCommunity.StatusCode);

        using var globalInvitation = await SendWithCsrfAsync(globalClient,
            $"/api/communities/{communities[0]}/invitations", new { personId = invitationPeople[0], email = invitedEmail });
        Assert.Equal(HttpStatusCode.Forbidden, globalInvitation.StatusCode);
    }

    private static async Task SignInAsync(HttpClient client, string email, string password)
    {
        using var response = await SendWithCsrfAsync(client, "/api/session/login", new { email, password });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> SendWithCsrfAsync(HttpClient client, string path, object body, HttpMethod? method = null)
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        await AddCsrfTokenAsync(client, request);
        return await client.SendAsync(request);
    }

    private static async Task AddCsrfTokenAsync(HttpClient client, HttpRequestMessage request)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/session/csrf");
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
    }
}

internal sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PostgresSessionTests.ConnectionVariable)))
            Skip = "Set COMUNITAPP_TEST_POSTGRES to run against a dedicated PostgreSQL database.";
    }
}
