using ComunitApp.Application.Collections;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/communities/{community:guid}/sepa-settings/schedules/{account:guid}")]
public sealed class CollectionSchedulesController(CollectionScheduleService service, IAntiforgery csrf) : BaseController(csrf)
{
    [HttpGet]
    public async Task<IResult> Get(Guid community, Guid account, [FromQuery] DateOnly? collectionDate, CancellationToken ct) =>
        Respond(await service.GetAsync(community, account, collectionDate, ct));

    [HttpPut]
    public Task<IResult> Save(Guid community, Guid account, SaveCollectionSchedule input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.SaveAsync(community, account, input, ct));
}
