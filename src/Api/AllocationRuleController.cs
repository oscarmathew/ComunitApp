using ComunitApp.Application.Allocation;
using ComunitApp.Application.Common;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/allocation-rules")]
public sealed class AllocationRuleController(AllocationRuleService service, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> ListAsync(Guid communityId, CancellationToken cancellationToken, [FromQuery] int page = 1, [FromQuery] int pageSize = 50,
        [FromQuery] string? search = null, [FromQuery] string? sortBy = null, [FromQuery] bool descending = false, [FromQuery] bool window = false)
    {
        var result = await service.ListAsync(communityId, new PageQuery(page, pageSize, search, sortBy, descending, window), cancellationToken);
        return RespondPage(result, window, page, pageSize);
    }
    [HttpGet("{ruleId:guid}")]
    public async Task<IResult> GetAsync(Guid communityId, Guid ruleId, CancellationToken cancellationToken) => Respond(await service.GetAsync(communityId, ruleId, cancellationToken));
    [HttpGet("{ruleId:guid}/history")]
    public async Task<IResult> HistoryAsync(Guid communityId, Guid ruleId, CancellationToken cancellationToken, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, [FromQuery] bool window = false) =>
        RespondPage(await service.HistoryAsync(communityId, ruleId, new PageQuery(page, pageSize, IncludeNext: window), cancellationToken), window, page, pageSize);
    [HttpGet("{ruleId:guid}/preview")]
    public async Task<IResult> PreviewAsync(Guid communityId, Guid ruleId, [FromQuery] string amount, CancellationToken cancellationToken, [FromQuery] DateTimeOffset? at = null) =>
        Respond(await service.PreviewAsync(communityId, ruleId, new AllocationPreviewInput(amount, at), cancellationToken));
    [HttpPost]
    public Task<IResult> CreateAsync(Guid communityId, AllocationRuleInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.CreateAsync(communityId, input, cancellationToken), id => TypedResults.Created($"/api/communities/{communityId}/allocation-rules/{id}", new { id }));
    [HttpPut("{ruleId:guid}")]
    public Task<IResult> ChangeAsync(Guid communityId, Guid ruleId, AllocationRuleInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.ChangeAsync(communityId, ruleId, input, cancellationToken), _ => TypedResults.NoContent());
}
