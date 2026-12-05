using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Api;

internal static class PropertyEndpoints
{
    public static void MapPropertyEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/communities/{communityId:guid}/properties").RequireAuthorization();
        group.MapGet("/", ListAsync);
        group.MapGet("/{propertyId:guid}", GetAsync);
        group.MapPost("/", CreateAsync);
        group.MapPut("/{propertyId:guid}", UpdateAsync);
    }

    private static async Task<bool> CanReadAsync(Guid communityId, HttpContext http,
        UserManager<ApplicationUser> users, CommunityDbContext db, CancellationToken cancellationToken)
    {
        var user = await users.GetUserAsync(http.User);
        return user is not null && (await users.IsInRoleAsync(user, "GlobalAdministrator") ||
            await db.CommunityMemberships.AnyAsync(item => item.CommunityId == communityId &&
                item.UserId == user.Id, cancellationToken));
    }

    private static IQueryable<Property> ReadProperties(CommunityDbContext db, Guid communityId) =>
        db.Properties.AsNoTracking().Where(item => item.CommunityId == communityId);

    private static async Task<IResult> ListAsync(Guid communityId, HttpContext http,
        UserManager<ApplicationUser> users, CommunityDbContext db, CancellationToken cancellationToken)
    {
        if (!await CanReadAsync(communityId, http, users, db, cancellationToken) ||
            !await db.Communities.AnyAsync(item => item.Id == communityId, cancellationToken))
            return TypedResults.Problem(statusCode: 404);
        return TypedResults.Ok(await ReadProperties(db, communityId).OrderBy(item => item.Name)
            .ThenBy(item => item.Id).Select(item => new PropertyDetails(item.Id, item.Name, item.Kind))
            .ToListAsync(cancellationToken));
    }

    private static async Task<IResult> GetAsync(Guid communityId, Guid propertyId, HttpContext http,
        UserManager<ApplicationUser> users, CommunityDbContext db, CancellationToken cancellationToken)
    {
        if (!await CanReadAsync(communityId, http, users, db, cancellationToken))
            return TypedResults.Problem(statusCode: 404);
        var property = await ReadProperties(db, communityId).Where(item => item.Id == propertyId)
            .Select(item => new PropertyDetails(item.Id, item.Name, item.Kind))
            .SingleOrDefaultAsync(cancellationToken);
        return property is null ? TypedResults.Problem(statusCode: 404) : TypedResults.Ok(property);
    }

    private static async Task<IResult> CreateAsync(Guid communityId, PropertyInput request,
        HttpContext http, IAntiforgery antiforgery, UserManager<ApplicationUser> users,
        CommunityDbContext db, CancellationToken cancellationToken)
    {
        if (!await antiforgery.IsRequestValidAsync(http))
            return TypedResults.Problem(statusCode: 400);
        var userId = users.GetUserId(http.User);
        if (!Guid.TryParse(userId, out var id) || !await db.CommunityMemberships.AnyAsync(
            item => item.CommunityId == communityId && item.UserId == id && item.IsAdministrator,
            cancellationToken))
            return TypedResults.Problem(statusCode: 404);
        if (!Valid(request)) return TypedResults.Problem(statusCode: 400);
        var property = new Property
        {
            CommunityId = communityId, Id = Guid.NewGuid(), Name = request.Name.Trim(), Kind = request.Kind,
        };
        db.Properties.Add(property);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Created($"/api/communities/{communityId}/properties/{property.Id}",
            new PropertyDetails(property.Id, property.Name, property.Kind));
    }

    private static async Task<IResult> UpdateAsync(Guid communityId, Guid propertyId,
        PropertyInput request, HttpContext http, IAntiforgery antiforgery,
        UserManager<ApplicationUser> users, CommunityDbContext db, CancellationToken cancellationToken)
    {
        if (!await antiforgery.IsRequestValidAsync(http)) return TypedResults.Problem(statusCode: 400);
        if (!Valid(request)) return TypedResults.Problem(statusCode: 400);
        if (!Guid.TryParse(users.GetUserId(http.User), out var userId))
            return TypedResults.Problem(statusCode: 401);
        var changed = await db.Properties.Where(item => item.CommunityId == communityId &&
            item.Id == propertyId && db.CommunityMemberships.Any(membership =>
                membership.CommunityId == item.CommunityId && membership.UserId == userId &&
                membership.IsAdministrator))
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.Name, request.Name.Trim())
                .SetProperty(item => item.Kind, request.Kind), cancellationToken);
        return changed == 0 ? TypedResults.Problem(statusCode: 404) : TypedResults.NoContent();
    }

    private static bool Valid(PropertyInput request) => !string.IsNullOrWhiteSpace(request.Name) &&
        request.Name.Trim().Length <= 100 && request.Kind is "Residential" or "Commercial";

    internal sealed record PropertyInput(string Name, string Kind);
    internal sealed record PropertyDetails(Guid Id, string Name, string Kind);
}
