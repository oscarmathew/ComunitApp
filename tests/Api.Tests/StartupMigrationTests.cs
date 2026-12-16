using ComunitApp.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class StartupMigrationTests
{
    [PostgresFact]
    public async Task StartupAppliesPendingMigrationsWhenEnabled()
    {
        await using var fixture = await ContractDatabase.CreateAsync("0");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b
            .UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString)
            .UseSetting(DatabaseMigrations.StartupSetting, "true"));
        using var client = factory.CreateClient();

        await using var db = fixture.Context();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.NotEmpty(await db.Database.GetAppliedMigrationsAsync());
    }

    [PostgresFact]
    public async Task StartupLeavesTheSchemaUntouchedByDefault()
    {
        await using var fixture = await ContractDatabase.CreateAsync("0");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b
            .UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString));
        using var client = factory.CreateClient();

        await using var db = fixture.Context();
        Assert.Empty(await db.Database.GetAppliedMigrationsAsync());
    }
}
