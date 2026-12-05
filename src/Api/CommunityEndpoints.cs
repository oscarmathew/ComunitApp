using ComunitApp.Application.Communities;
using Microsoft.AspNetCore.Antiforgery;

namespace ComunitApp.Api;

internal static class CommunityEndpoints
{
    public static void MapCommunityEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/communities").RequireAuthorization();
        group.MapGet("/{communityId:guid}", async (Guid communityId, CommunityService service, CancellationToken ct) =>
            (await service.GetAsync(communityId, ct)).ToHttp());
        group.MapPost("/", async (CommunityInput input, HttpContext http, IAntiforgery csrf,
            CommunityService service, CancellationToken ct) =>
        {
            if (!await csrf.IsRequestValidAsync(http)) return TypedResults.Problem(statusCode: 400);
            return (await service.CreateAsync(input, ct)).ToHttp(value =>
                TypedResults.Created($"/api/communities/{value.Id}", value));
        });
        group.MapPut("/{communityId:guid}", async (Guid communityId, CommunityInput input,
            HttpContext http, IAntiforgery csrf, CommunityService service, CancellationToken ct) =>
        {
            if (!await csrf.IsRequestValidAsync(http)) return TypedResults.Problem(statusCode: 400);
            return (await service.UpdateAsync(communityId, input, ct)).ToHttp(_ => TypedResults.NoContent());
        });
    }
}
