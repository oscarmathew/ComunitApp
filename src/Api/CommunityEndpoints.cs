using ComunitApp.Domain.Communities;
using Microsoft.AspNetCore.Antiforgery;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Api;

internal static class CommunityEndpoints
{
    public static void MapCommunityEndpoints(this WebApplication app)
    {
        app.MapPost("/api/communities", CreateAsync).RequireAuthorization();
        app.MapPut("/api/communities/{communityId:guid}", UpdateAsync).RequireAuthorization();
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

    private static bool IsValid(CommunityInput request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 200 ||
            string.IsNullOrWhiteSpace(request.TimeZoneId) || request.TimeZoneId.Length > 100)
            return false;
        return TimeZoneInfo.TryFindSystemTimeZoneById(request.TimeZoneId, out _);
    }

    private static async Task<IResult> CreateAsync(
        CommunityInput request, HttpContext http, IAntiforgery antiforgery,
        UserManager<ApplicationUser> users, CommunityDbContext db, CancellationToken cancellationToken)
    {
        if (!await antiforgery.IsRequestValidAsync(http))
            return TypedResults.Problem(statusCode: 400);
        var user = await users.GetUserAsync(http.User);
        if (user is null || !await users.IsInRoleAsync(user, "GlobalAdministrator"))
            return TypedResults.Problem(statusCode: 403);
        if (!IsValid(request))
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["community"] = ["A name and a valid time zone are required."],
            });
        var community = new Community
        {
            Id = Guid.NewGuid(), Name = request.Name.Trim(), TimeZoneId = request.TimeZoneId,
        };
        db.Communities.Add(community);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Created($"/api/communities/{community.Id}",
            new CommunityDetails(community.Id, community.Name, community.TimeZoneId));
    }

    private static async Task<IResult> UpdateAsync(
        Guid communityId, CommunityInput request, HttpContext http, IAntiforgery antiforgery,
        UserManager<ApplicationUser> users, CommunityDbContext db, CancellationToken cancellationToken)
    {
        if (!await antiforgery.IsRequestValidAsync(http))
            return TypedResults.Problem(statusCode: 400);
        if (!Guid.TryParse(users.GetUserId(http.User), out var userId))
            return TypedResults.Problem(statusCode: 401);
        if (!IsValid(request))
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["community"] = ["A name and a valid time zone are required."],
            });
        var changed = await db.Communities.Where(item => item.Id == communityId &&
            db.CommunityMemberships.Any(membership => membership.CommunityId == item.Id &&
                membership.UserId == userId && membership.IsAdministrator))
            .ExecuteUpdateAsync(update => update
                .SetProperty(item => item.Name, request.Name.Trim())
                .SetProperty(item => item.TimeZoneId, request.TimeZoneId), cancellationToken);
        return changed == 0 ? TypedResults.Problem(statusCode: 404) : TypedResults.NoContent();
    }

    internal sealed record CommunityInput(string Name, string TimeZoneId);
    internal sealed record CommunityDetails(Guid Id, string Name, string TimeZoneId);
}
