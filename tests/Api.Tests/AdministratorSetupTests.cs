using ComunitApp.Api;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class AdministratorSetupTests
{
    [PostgresFact]
    public async Task FirstAccountIsAtomicAndGlobalAssignmentIsRepeatable()
    {
        var connection = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable(PostgresSessionTests.ConnectionVariable));
        var schema = "setup_" + Guid.NewGuid().ToString("N");
        await using var sql = new NpgsqlConnection(connection.ConnectionString);
        await sql.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE SCHEMA {schema}", sql);
        await create.ExecuteNonQueryAsync();
        connection.SearchPath = schema;
        try
        {
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(
                builder => builder.UseSetting("ConnectionStrings:Postgres", connection.ConnectionString));
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<CommunityDbContext>();
            await db.Database.MigrateAsync();
            var settings = new Dictionary<string, string?>
            {
                ["Setup:Email"] = "first@example.test",
                ["Setup:Scope"] = "global",
                ["Setup:CreateFirstAccount"] = "true",
                ["Setup:EmailOwnershipVerified"] = "true",
                ["Setup:Password"] = "weak",
            };
            IConfiguration Config() => new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => AdministratorSetup.RunAsync(factory.Services, Config()));
            Assert.False(await db.Users.AnyAsync());
            settings["Setup:Password"] = "Development-test!8712";
            await AdministratorSetup.RunAsync(factory.Services, Config());
            await AdministratorSetup.RunAsync(factory.Services, Config());
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByEmailAsync("first@example.test");
            Assert.NotNull(user);
            Assert.True(await users.IsInRoleAsync(user, "GlobalAdministrator"));
            settings["Setup:Email"] = "second@example.test";
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => AdministratorSetup.RunAsync(factory.Services, Config()));
            Assert.Equal(1, await db.Users.CountAsync());
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP SCHEMA {schema} CASCADE", sql);
            await drop.ExecuteNonQueryAsync();
        }
    }
}
