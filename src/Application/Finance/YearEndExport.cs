using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;

namespace ComunitApp.Application.Finance;

// Standard export: free text (bank concept, reference and issuer, expense descriptions, reasons, the closing agreement
// and people's names) may carry personal data, so only IDs, relations, amounts, dates and configured names are read.
// Names come from the ledger saved at closure; a missing origin stays null so it is never shown as zero.
public sealed record YearEndExpenseLine(Guid Id, DateOnly Date, string Category, string? Origin, string Amount, string Remaining);
public sealed record YearEndIncomeLine(Guid Id, Guid Movement, DateOnly Date, string Amount);
public sealed record YearEndReceiptLine(Guid Id, string Kind, int? Version, string Property, DateOnly DueDate,
    string Amount, string Remaining);
// ErrorCodes are the importer's technical codes; an empty value marks a valid row.
public sealed record YearEndMovementLine(Guid Id, Guid Account, int RowNumber, DateOnly? Date, DateOnly? ValueDate,
    string? Amount, string ErrorCodes);
// One row per registration and one per undo, linked by the event ID, so a later undo never rewrites an earlier row.
// Line is the expense or receipt line the event changes (the credit line itself for supplier credits); Origin is the
// payment allocation a bank return reverses.
public sealed record YearEndTraceLine(Guid Event, string Action, string Kind, Guid Movement, DateOnly? BankDate,
    string Target, Guid TargetId, bool TargetIncluded, Guid Line, bool LineIncluded, Guid? Origin, string Amount,
    DateTimeOffset RecordedAt);

public sealed record YearEndExport(string Community, YearEndReview Review,
    IReadOnlyList<YearEndExpenseLine> Expenses, IReadOnlyList<YearEndReceiptLine> Receipts,
    IReadOnlyList<YearEndMovementLine> Movements, IReadOnlyList<YearEndTraceLine> Trace,
    IReadOnlyList<YearEndIncomeLine>? OtherIncomes = null)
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
