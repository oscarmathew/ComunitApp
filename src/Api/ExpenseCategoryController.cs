using ComunitApp.Application.Common;
using ComunitApp.Application.Expenses;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{communityId:guid}/expense-categories")]
public sealed class ExpenseCategoryController(ExpenseCategoryService service, IAntiforgery antiforgery) : BaseController(antiforgery)
{
    [HttpGet]
    public async Task<IResult> ListAsync(Guid communityId, CancellationToken cancellationToken, [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50, [FromQuery] string? search = null, [FromQuery] string? sortBy = null, [FromQuery] bool descending = false) =>
        Respond(await service.ListAsync(communityId, new PageQuery(page, pageSize, search, sortBy, descending), cancellationToken));
    [HttpGet("{categoryId:guid}")]
    public async Task<IResult> GetAsync(Guid communityId, Guid categoryId, CancellationToken cancellationToken) => Respond(await service.GetAsync(communityId, categoryId, cancellationToken));
    [HttpGet("{categoryId:guid}/history")]
    public async Task<IResult> HistoryAsync(Guid communityId, Guid categoryId, CancellationToken cancellationToken, [FromQuery] int page = 1, [FromQuery] int pageSize = 50) =>
        Respond(await service.HistoryAsync(communityId, categoryId, new PageQuery(page, pageSize), cancellationToken));
    [HttpPost]
    public Task<IResult> CreateAsync(Guid communityId, ExpenseCategoryInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.CreateAsync(communityId, input, cancellationToken), category => TypedResults.Created($"/api/communities/{communityId}/expense-categories/{category.Id}", category));
    [HttpPut("{categoryId:guid}")]
    public Task<IResult> UpdateAsync(Guid communityId, Guid categoryId, ExpenseCategoryInput input, CancellationToken cancellationToken) =>
        ExecuteWriteAsync(() => service.UpdateAsync(communityId, categoryId, input, cancellationToken), _ => TypedResults.NoContent());
}
