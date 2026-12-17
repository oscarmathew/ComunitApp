using ComunitApp.Application.Collections;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{community:guid}/sepa-settings")]
public sealed class SepaSettingsController(SepaSettingsService service, IAntiforgery antiforgery)
    : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> GetAsync(Guid community, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return Respond(await service.GetAsync(community, ct));
    }

    [HttpPut]
    public Task<IResult> SaveAsync(Guid community, SaveSepaSettings input, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return ExecuteWriteAsync(() => service.SaveAsync(community, input, ct));
    }
}
