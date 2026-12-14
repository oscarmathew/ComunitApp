using ComunitApp.Application.Expenses;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api")]
public sealed class CategoryCatalogController(CategoryCatalogService service, IAntiforgery csrf) : BaseController(csrf)
{
    private const string Local = "communities/{community:guid}/expense-categories";

    [HttpGet("category-templates")]
    public async Task<IResult> Global(CancellationToken ct) => Respond(await service.ReadAsync(null, ct));

    [HttpPost("category-templates")]
    public Task<IResult> Change(CatalogChange input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.ChangeAsync(input, ct));

    [HttpGet(Local + "/templates")]
    public async Task<IResult> Templates(Guid community, CancellationToken ct) =>
        Respond(await service.ReadAsync(community, ct));

    [HttpPost(Local + "/import")]
    public Task<IResult> Import(Guid community, CategoryCopy[] input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.CopyAsync(community, input, ct));

    [HttpPost(Local + "/preview")]
    [RequestSizeLimit(2162688)]
    public async Task<IResult> Preview(Guid community, [FromForm] IFormFile file, CancellationToken ct)
    {
        if (!await IsCsrfValidAsync() || file.Length is < 1 or > 2097152) return TypedResults.Problem(statusCode: 400);
        await using var stream = file.OpenReadStream();
        return Respond(await service.PreviewAsync(community, stream, Path.GetExtension(file.FileName).ToLowerInvariant(), ct));
    }
}
