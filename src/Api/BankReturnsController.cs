using ComunitApp.Application.Finance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[Route("api/communities/{community:guid}")]
public sealed class BankReturnsController(BankReturnService service, IAntiforgery csrf) : BaseController(csrf)
{
    private const string Returns = "statements/{batch:guid}/rows/{row:guid}/returns";

    [HttpGet(Returns)]
    public async Task<IResult> Review(Guid community, Guid batch, Guid row, CancellationToken ct, int page = 1) =>
        Respond(await service.ReviewAsync(new(community, batch, row), new(page, 25), ct));

    [HttpPost(Returns)]
    public Task<IResult> Register(Guid community, Guid batch, Guid row, ReturnInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.RegisterAsync(new(community, batch, row), input, ct));

    [HttpPost(Returns + "/{id:guid}/cancellations")]
    public Task<IResult> Cancel(Guid community, Guid batch, Guid row, Guid id, ReversalInput input, CancellationToken ct) =>
        ExecuteWriteAsync(() => service.CancelAsync(new(community, batch, row), id, input, ct));

    [HttpGet("outstanding-receipts")]
    public async Task<IResult> Outstanding(Guid community, CancellationToken ct, int page = 1, string? search = null)
    {
        Response.Headers.CacheControl = "no-store";
        return Respond(await service.OutstandingAsync(community, new(page, 20, search), ct));
    }

    [HttpGet("outstanding-receipts/export")]
    public async Task<IResult> Export(Guid community, CancellationToken ct, string? search = null)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return Respond(await service.ExportOutstandingAsync(community, search, ct),
            bytes => TypedResults.File(bytes, "text/csv; charset=utf-8", "comunitapp-impagats.csv"));
    }
}
