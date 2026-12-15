using ComunitApp.Application.Finance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/communities/{community:guid}/receipts/ordinary/{id:guid}/changes")]
public sealed class OrdinaryChangesController(OrdinaryChangeService service, IAntiforgery csrf) : BaseController(csrf)
{
    [HttpGet]
    public async Task<IResult> Review(Guid community, Guid id, CancellationToken ct) =>
        Respond(await service.ReviewAsync(community, id, ct));

    [HttpPost]
    public Task<IResult> Change(Guid community, Guid id, OrdinaryChangeInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.ChangeAsync(community, id, input, ct));
}
