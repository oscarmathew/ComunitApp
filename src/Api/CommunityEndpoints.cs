using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Api;

internal static class CommunityEndpoints
{
    public static void MapCommunityEndpoints(this WebApplication app)
    {
        app.MapGet("/api/communities/{communityId:guid}", GetAsync).RequireAuthorization();
    }

    private static async Task<IResult> GetAsync(
        Guid communityId, HttpContext http, UserManager<ApplicationUser> users,
        CommunityDbContext db, CancellationToken cancellationToken)
    {
        var user = await users.GetUserAsync(http.User);
        if (user is null)
            return TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized);

        var global = await users.IsInRoleAsync(user, "GlobalAdministrator");
        var community = await db.Communities.AsNoTracking()
            .Where(item => item.Id == communityId &&
                (global || db.CommunityMemberships.Any(membership =>
                    membership.CommunityId == item.Id && membership.UserId == user.Id)))
            .Select(item => new CommunityDetails(item.Id, item.Name, item.TimeZoneId))
            .SingleOrDefaultAsync(cancellationToken);

        return community is null
            ? TypedResults.Problem(statusCode: StatusCodes.Status404NotFound)
            : TypedResults.Ok(community);
    }

    internal sealed record CommunityDetails(Guid Id, string Name, string TimeZoneId);
}
