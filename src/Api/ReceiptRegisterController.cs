using ComunitApp.Application.Finance;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ComunitApp.Api;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/communities/{community:guid}/receipts")]
public sealed class ReceiptRegisterController(ReceiptRegisterService service, IAntiforgery csrf) : BaseController(csrf)
{
    [HttpGet]
    public async Task<IResult> List(Guid community, [FromQuery] ReceiptQuery query, CancellationToken ct) =>
        Respond(await service.ReadAsync(community, query, ct));

    [HttpGet("{kind}/{property:guid}/{id:guid}/history")]
    public async Task<IResult> History(Guid community, string kind, Guid property, Guid id, CancellationToken ct) =>
        Respond(await service.HistoryAsync(new(community, kind, property, id), ct));

    [HttpGet("export")]
    public async Task<IResult> Export(Guid community, [FromQuery] ReceiptQuery query, CancellationToken ct)
    {
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return Respond(await service.ExportAsync(community, query, ct),
            bytes => TypedResults.File(bytes, "text/csv; charset=utf-8", "comunitapp-rebuts.csv"));
    }
}
