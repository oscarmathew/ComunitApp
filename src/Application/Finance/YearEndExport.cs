using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;

namespace ComunitApp.Application.Finance;

// Names come from the ledger saved at closure; a missing origin stays null so it is never shown as zero.
public sealed record YearEndExpenseLine(Guid Id, DateOnly Date, string Category, string Description, string? Origin,
    string Amount, string Remaining);
public sealed record YearEndReceiptLine(Guid Id, string Kind, int? Version, string Property, DateOnly DueDate,
    string Amount, string Remaining);
// Standard export: bank concept, reference and issuer are free text that may carry personal data, so they are omitted.
public sealed record YearEndMovementLine(Guid Id, Guid Account, int RowNumber, DateOnly? Date, DateOnly? ValueDate,
    string? Amount);
public sealed record YearEndTraceLine(string Kind, Guid Movement, DateOnly? BankDate, string Target, Guid TargetId,
    string Amount, DateTimeOffset RecordedAt, DateTimeOffset? UndoneAt, string? Reason);

public sealed record YearEndExport(string Community, YearEndReview Review, string? ClosedBy,
    IReadOnlyList<YearEndExpenseLine> Expenses, IReadOnlyList<YearEndReceiptLine> Receipts,
    IReadOnlyList<YearEndMovementLine> Movements, IReadOnlyList<YearEndTraceLine> Trace)
{
    public bool Provisional => Review.Closure is null;
}

public interface IYearEndExportReader
{
    Task<YearEndExport?> ExportAsync(Guid community, Guid actor, DateOnly start, CancellationToken ct);
}

public interface IYearEndExportWriter
{
    byte[] Write(YearEndExport export);
}

public sealed class YearEndExportService(ICurrentAccount account, IYearEndExportReader reader, IYearEndExportWriter writer)
    : BaseLogic(account)
{
    public async Task<Outcome<YearEndFile>> ExportAsync(Guid community, DateOnly start, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor) return Outcome<YearEndFile>.Fail(Failure.Unauthorized);
        var export = await reader.ExportAsync(community, actor, start, ct);
        if (export is null) return Outcome<YearEndFile>.Fail(Failure.NotFound);
        var name = $"comunitapp-exercici-{start:yyyy-MM-dd}{(export.Provisional ? "-provisional" : "")}.zip";
        return Outcome<YearEndFile>.Success(new(writer.Write(export), name));
    }
}

public sealed record YearEndFile(byte[] Content, string FileName);
