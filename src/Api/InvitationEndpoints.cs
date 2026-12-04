using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure;
using ComunitApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComunitApp.Api;

internal static class InvitationEndpoints
{
    public static void MapInvitationEndpoints(this WebApplication app)
    {
        app.MapPost("/api/communities/{communityId:guid}/invitations", IssueAsync)
            .RequireAuthorization();
        app.MapPost("/api/invitations/accept", AcceptAsync).RequireRateLimiting("login");
    }

    private static async Task<IResult> IssueAsync(
        Guid communityId, IssueRequest request, HttpContext http, IAntiforgery antiforgery,
        UserManager<ApplicationUser> users, CommunityDbContext db, TimeProvider time,
        CancellationToken cancellationToken)
    {
        if (!await antiforgery.IsRequestValidAsync(http))
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest);

        if (!Guid.TryParse(users.GetUserId(http.User), out var userId) ||
            !await db.CommunityMemberships.AnyAsync(
                item => item.CommunityId == communityId && item.UserId == userId && item.IsAdministrator,
                cancellationToken))
            return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden);

        var email = request.Email?.Trim();
        if (string.IsNullOrEmpty(email) || email.Length > 256 || !new EmailAddressAttribute().IsValid(email))
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest);

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var invitation = new CommunityInvitation
        {
            Id = Guid.NewGuid(),
            CommunityId = communityId,
            IssuedByUserId = userId,
            Email = email,
            TokenHash = HashToken(token),
            ExpiresAt = time.GetUtcNow().AddDays(3),
        };
        db.CommunityInvitations.Add(invitation);
        await db.SaveChangesAsync(cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(new IssuedInvitation(token, invitation.ExpiresAt));
    }

    private static async Task<IResult> AcceptAsync(
        AcceptRequest request, HttpContext http, IAntiforgery antiforgery,
        UserManager<ApplicationUser> users, CommunityDbContext db, TimeProvider time,
        CancellationToken cancellationToken)
    {
        if (!await antiforgery.IsRequestValidAsync(http) || request.Token?.Length != 64)
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest);

        var now = time.GetUtcNow();
        var hash = HashToken(request.Token);
        var eligible = db.CommunityInvitations.Where(item =>
            item.TokenHash == hash && item.AcceptedAt == null && item.ExpiresAt > now &&
            db.CommunityMemberships.Any(membership => membership.CommunityId == item.CommunityId &&
                membership.UserId == item.IssuedByUserId && membership.IsAdministrator));
        var invitation = await eligible.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (invitation is null)
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound);

        var user = await users.FindByEmailAsync(invitation.Email);
        if (user is not null && users.GetUserId(http.User) != user.Id.ToString())
            return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var consumed = await eligible.ExecuteUpdateAsync(
            update => update.SetProperty(item => item.AcceptedAt, now), cancellationToken);
        if (consumed == 0)
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound);

        try
        {
            if (user is null)
            {
                if (http.User.Identity?.IsAuthenticated == true ||
                    string.IsNullOrEmpty(request.Password) || request.Password.Length > 1024)
                    return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest);

                user = new ApplicationUser
                {
                    Id = Guid.NewGuid(),
                    Email = invitation.Email,
                    UserName = invitation.Email,
                    EmailConfirmed = true,
                };
                var created = await users.CreateAsync(user, request.Password);
                if (!created.Succeeded)
                {
                    var errors = created.Errors.Select(error => error.Description).ToArray();
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["account"] = errors });
                }
            }

            if (!await db.CommunityMemberships.AnyAsync(
                item => item.CommunityId == invitation.CommunityId && item.UserId == user.Id,
                cancellationToken))
            {
                db.CommunityMemberships.Add(new CommunityMembership
                {
                    CommunityId = invitation.CommunityId,
                    UserId = user.Id,
                });
                await db.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return TypedResults.NoContent();
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict);
        }
    }

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    internal sealed record IssueRequest(string? Email);
    internal sealed record AcceptRequest(string? Token, string? Password);
    internal sealed record IssuedInvitation(string Token, DateTimeOffset ExpiresAt);
}
