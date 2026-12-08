using ComunitApp.Application.Governance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace ComunitApp.Api;
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/communities/{communityId:guid}/board")]
public sealed class BoardController(BoardService service, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> Get(Guid communityId, CancellationToken ct) => Respond(await service.GetAsync(communityId, ct));
    [HttpPost]
    public Task<IResult> Save(Guid communityId, BoardInput input, CancellationToken ct) => ExecuteWriteAsync(() => service.SaveAsync(communityId, input, ct));
    [HttpGet("history")]
    public async Task<IResult> History(Guid communityId, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 50) => Respond(await service.HistoryAsync(communityId, new(page, pageSize), ct));
    [HttpGet("history/{revisionId:guid}")]
    public async Task<IResult> Revision(Guid communityId, Guid revisionId, CancellationToken ct) => Respond(await service.RevisionAsync(communityId, revisionId, ct));
}
