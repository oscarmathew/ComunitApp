using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Api;

public static class AdministratorSetup
{
    public static async Task RunAsync(IServiceProvider services, IConfiguration configuration)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CommunityDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var email = configuration["Setup:Email"]
            ?? throw new InvalidOperationException("Set Setup__Email to an existing confirmed account.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        // Serialize local setup commands so concurrent first-account creation stays atomic.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(81423601)");
        var user = await users.FindByEmailAsync(email);
        if (user is null && configuration["Setup:CreateFirstAccount"] == "true")
        {
            if (await db.Users.AnyAsync())
                throw new InvalidOperationException("First-account setup requires an empty user database.");
            if (configuration["Setup:Scope"] != "global" ||
                configuration["Setup:EmailOwnershipVerified"] != "true")
                throw new InvalidOperationException("First-account setup requires global scope and verified email ownership.");
            var password = configuration["Setup:Password"]
                ?? throw new InvalidOperationException("Set Setup__Password through the process environment.");
            user = new ApplicationUser
            {
                Id = Guid.NewGuid(), Email = email, UserName = email, EmailConfirmed = true,
            };
            EnsureSuccess(await users.CreateAsync(user, password));
        }

        if (user is null || !user.EmailConfirmed)
            throw new InvalidOperationException("A confirmed account is required.");

        if (configuration["Setup:Scope"] == "global")
        {
            const string role = "GlobalAdministrator";
            if (!await roles.RoleExistsAsync(role))
                EnsureSuccess(await roles.CreateAsync(new IdentityRole<Guid>(role)));
            if (!await users.IsInRoleAsync(user, role))
                EnsureSuccess(await users.AddToRoleAsync(user, role));
        }
        else if (Guid.TryParse(configuration["Setup:CommunityId"], out var communityId))
        {
            var membership = await db.CommunityMemberships.SingleAsync(
                item => item.CommunityId == communityId && item.UserId == user.Id);
            membership.IsAdministrator = true;
            await db.SaveChangesAsync();
        }
        else
        {
            throw new InvalidOperationException("Set Setup__Scope=global or Setup__CommunityId.");
        }

        await transaction.CommitAsync();
    }

    private static void EnsureSuccess(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(", ", result.Errors.Select(error => error.Code)));
    }
}
