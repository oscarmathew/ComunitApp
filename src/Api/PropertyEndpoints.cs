using ComunitApp.Application.Properties;
using Microsoft.AspNetCore.Antiforgery;

namespace ComunitApp.Api;

internal static class PropertyEndpoints
{
    public static void MapPropertyEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/communities/{communityId:guid}/properties").RequireAuthorization();
        group.MapGet("/", async (Guid communityId, PropertyService service, CancellationToken ct) =>
            (await service.ListAsync(communityId, ct)).ToHttp());
        group.MapGet("/{propertyId:guid}", async (Guid communityId, Guid propertyId, PropertyService service, CancellationToken ct) =>
            (await service.GetAsync(communityId, propertyId, ct)).ToHttp());
        group.MapPost("/", async (Guid communityId, PropertyInput input, HttpContext http,
            IAntiforgery csrf, PropertyService service, CancellationToken ct) =>
        {
            if (!await csrf.IsRequestValidAsync(http)) return TypedResults.Problem(statusCode: 400);
            return (await service.CreateAsync(communityId, input, ct)).ToHttp(value =>
                TypedResults.Created($"/api/communities/{communityId}/properties/{value.Id}", value));
        });
        group.MapPut("/{propertyId:guid}", async (Guid communityId, Guid propertyId, PropertyInput input,
            HttpContext http, IAntiforgery csrf, PropertyService service, CancellationToken ct) =>
        {
            if (!await csrf.IsRequestValidAsync(http)) return TypedResults.Problem(statusCode: 400);
            return (await service.UpdateAsync(communityId, propertyId, input, ct)).ToHttp(_ => TypedResults.NoContent());
        });
    }
}
