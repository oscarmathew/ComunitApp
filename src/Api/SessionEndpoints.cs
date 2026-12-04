using Microsoft.AspNetCore.Authentication;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Api;

internal static class SessionEndpoints
{
    public static void MapSessionEndpoints(this WebApplication app)
    {
        var session = app.MapGroup("/api/session");

        session.MapGet("/csrf", (HttpContext http, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(http);
            return TypedResults.Ok(new CsrfToken(tokens.RequestToken!));
        });

        session.MapGet("/capabilities", async (HttpContext http, UserManager<ApplicationUser> users) =>
        {
            var user = await users.GetUserAsync(http.User);
            return TypedResults.Ok(new { canCreateCommunity = user is not null &&
                await users.IsInRoleAsync(user, "GlobalAdministrator") });
        }).RequireAuthorization();

        session.MapPost("/login", LoginAsync).RequireRateLimiting("login");
        session.MapPost("/logout", LogoutAsync).RequireAuthorization();
        session.MapGet("/communities", ListCommunitiesAsync).RequireAuthorization();
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request, HttpContext http, IAntiforgery antiforgery,
        UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn)
    {
        if (!await antiforgery.IsRequestValidAsync(http))
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest);

        if (string.IsNullOrWhiteSpace(request.Email) || request.Email.Length > 256 ||
            string.IsNullOrEmpty(request.Password) || request.Password.Length > 1024)
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest);

        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null)
            return TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized);

        var result = await signIn.PasswordSignInAsync(
            user, request.Password, isPersistent: false, lockoutOnFailure: true);

        if (result.RequiresTwoFactor)
            await http.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);

        return result.Succeeded
            ? TypedResults.NoContent()
            : TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized);
    }

    private static async Task<IResult> LogoutAsync(
        HttpContext http, IAntiforgery antiforgery, SignInManager<ApplicationUser> signIn)
    {
        if (!await antiforgery.IsRequestValidAsync(http))
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest);

        await signIn.SignOutAsync();
        return TypedResults.NoContent();
    }

    private static async Task<IResult> ListCommunitiesAsync(
        HttpContext http, UserManager<ApplicationUser> users, CommunityDbContext db,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(users.GetUserId(http.User), out var userId))
            return TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized);

        var user = await users.GetUserAsync(http.User);
        if (user is null)
            return TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized);

        var isGlobalAdministrator = await users.IsInRoleAsync(user, "GlobalAdministrator");
        var communities = await db.Communities.AsNoTracking()
            .Where(community => isGlobalAdministrator || db.CommunityMemberships.Any(
                membership => membership.CommunityId == community.Id && membership.UserId == userId))
            .OrderBy(community => community.Name).ThenBy(community => community.Id)
            .Select(community => new CommunitySummary(community.Id, community.Name, community.TimeZoneId,
                db.CommunityMemberships.Any(membership => membership.CommunityId == community.Id &&
                    membership.UserId == userId && membership.IsAdministrator)))
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(communities);
    }

    internal sealed record LoginRequest(string Email, string Password);
    internal sealed record CsrfToken(string Token);
    internal sealed record CommunitySummary(Guid Id, string Name, string TimeZoneId, bool CanInvite);
}
