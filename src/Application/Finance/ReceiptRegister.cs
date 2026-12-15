using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;

namespace ComunitApp.Application.Finance;

public sealed record ReceiptQuery(string? Search = null, string? Kind = null, string? Status = null,
    DateOnly? From = null, DateOnly? To = null, int Page = 1, int PageSize = 20,
    string SortBy = "dueDate", bool Descending = true);
public sealed record ReceiptKey(Guid Community, string Kind, Guid Property, Guid Id);
public sealed record ReceiptEvent(DateOnly Date, string Action, string Amount, string? Reason, DateTimeOffset RecordedAt);
public sealed record ReceiptRegister(IReadOnlyList<OutstandingReceipt> Items, int Page, int PageSize, bool HasNext,
    long Count, string Issued, string Paid, string Remaining, string Overdue, string Returned, DateOnly AsOf);

public interface IReceiptRegisterRepository
{
    Task<ReceiptRegister?> ReadAsync(Guid community, Guid actor, ReceiptQuery query, CancellationToken ct);
    Task<IReadOnlyList<ReceiptEvent>?> HistoryAsync(ReceiptKey key, Guid actor, CancellationToken ct);
}

public interface IReceiptRegisterCsv
{
    byte[] Write(ReceiptRegister report);
}

public sealed class ReceiptRegisterService(ICurrentAccount current, IReceiptRegisterRepository repository,
    IReceiptRegisterCsv csv) : BaseLogic(current)
{
    public const int Limit = 5000;

    private static bool ValidKind(string? kind) => kind is "Ordinary" or "Assessment";

    private async Task<Outcome<ReceiptRegister>> QueryAsync(Guid community, ReceiptQuery query, bool export, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<ReceiptRegister>.Fail(Failure.Unauthorized);
        var invalid = Validation.Check<ReceiptRegister, PageQuery>(new PageQueryValidator("dueDate", "property", "amount", "remaining"),
            new(query.Page, query.PageSize, query.Search, query.SortBy));
        if (invalid is not null) return invalid;
        if ((query.Kind is not null && !ValidKind(query.Kind)) || query.From > query.To ||
            query.Status is not (null or "paid" or "pending" or "partial" or "overdue" or "returned"))
            return Outcome<ReceiptRegister>.Invalid("filters", "receipts.filters.invalid");
        var report = await repository.ReadAsync(community, actor,
            export ? query with { Page = 1, PageSize = Limit } : query, ct);
        return report is null ? Outcome<ReceiptRegister>.Fail(Failure.NotFound) : Outcome<ReceiptRegister>.Success(report);
    }

    public Task<Outcome<ReceiptRegister>> ReadAsync(Guid community, ReceiptQuery query, CancellationToken ct) =>
        QueryAsync(community, query, false, ct);

    public async Task<Outcome<byte[]>> ExportAsync(Guid community, ReceiptQuery query, CancellationToken ct)
    {
        var result = await QueryAsync(community, query, true, ct);
        if (result.Value is not { } report) return new(null, result.Error, result.ValidationErrors);
        if (report.Count > Limit || report.Count != report.Items.Count)
            return Outcome<byte[]>.Invalid("filters", "report.export.tooMany");
        return Outcome<byte[]>.Success(csv.Write(report));
    }

    public async Task<Outcome<IReadOnlyList<ReceiptEvent>>> HistoryAsync(ReceiptKey key, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<IReadOnlyList<ReceiptEvent>>.Fail(Failure.Unauthorized);
        if (!ValidKind(key.Kind)) return Outcome<IReadOnlyList<ReceiptEvent>>.Invalid("kind", "receipts.kind.invalid");
        var rows = await repository.HistoryAsync(key, actor, ct);
        return rows is null ? Outcome<IReadOnlyList<ReceiptEvent>>.Fail(Failure.NotFound) :
            Outcome<IReadOnlyList<ReceiptEvent>>.Success(rows);
    }
}
