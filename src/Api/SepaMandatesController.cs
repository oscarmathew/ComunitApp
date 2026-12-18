using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{community:guid}/sepa-mandates")]
public sealed class SepaMandatesController(SepaMandateService service, IAntiforgery antiforgery)
    : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> ListAsync(Guid community, [FromQuery] Guid personId, CancellationToken ct,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50)
    {
        Response.Headers.CacheControl = "no-store";
        if (personId == Guid.Empty) return TypedResults.BadRequest();
        return Respond(await service.ListAsync(community, personId, new(page, pageSize), ct));
    }

    [HttpPost]
    public Task<IResult> RegisterAsync(Guid community, RegisterSepaMandate input, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return ExecuteWriteAsync(() => service.RegisterAsync(community, input, ct));
    }

    [HttpPost("{mandate:guid}/revocations")]
    public Task<IResult> RevokeAsync(Guid community, Guid mandate, RevokeSepaMandate input, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return ExecuteWriteAsync(() => service.RevokeAsync(community, mandate, input, ct));
    }

    [HttpGet("{mandate:guid}/holders")]
    public async Task<IResult> HoldersAsync(Guid community, Guid mandate, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return Respond(await service.HoldersAsync(community, mandate, ct));
    }

    [HttpPost("{mandate:guid}/holders")]
    public Task<IResult> ChangeHolderAsync(Guid community, Guid mandate, ChangeSepaMandateHolder input, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return ExecuteWriteAsync(() => service.ChangeHolderAsync(community, mandate, input, ct));
    }
}
