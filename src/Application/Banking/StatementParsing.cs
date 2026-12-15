using System.Text.Json.Serialization;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Application.Banking;

public sealed record StatementMapping(char Delimiter, string DateFormat, char DecimalSeparator, int DateColumn,
    int DescriptionColumn, int? AmountColumn, int? DebitColumn = null, int? CreditColumn = null,
    int? ValueDateColumn = null, int? ReferenceColumn = null, bool OutflowsAreNegative = true, bool HasHeader = true, int? CurrencyColumn = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? EmitterColumn = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int SkipRows = 0)
{
    public const int MaximumSkipRows = CsvStatementLayout.MaximumSkipRows;
    public CsvStatementLayout ToLayout() => new(Delimiter, DateFormat, DecimalSeparator, DateColumn,
        DescriptionColumn, AmountColumn, DebitColumn, CreditColumn, ValueDateColumn, ReferenceColumn,
        OutflowsAreNegative, HasHeader, CurrencyColumn, EmitterColumn, SkipRows);
    public bool IsValid()
    {
        if (SkipRows is < 0 or > MaximumSkipRows) return false;
        try { _ = ToLayout(); return true; }
        catch (DomainRuleException) { return false; }
    }
    public static StatementMapping FromLayout(CsvStatementLayout layout) => new(layout.Delimiter,
        layout.DateFormat, layout.DecimalSeparator, layout.DateColumn, layout.DescriptionColumn,
        layout.AmountColumn, layout.DebitColumn, layout.CreditColumn, layout.ValueDateColumn,
        layout.ReferenceColumn, layout.OutflowsAreNegative, layout.HasHeader, layout.CurrencyColumn, layout.EmitterColumn, layout.SkipRows);
}
public sealed record StatementRow(int RowNumber, DateOnly? Date, DateOnly? ValueDate, string Description,
    string? Amount, string? Reference, IReadOnlyList<string> Errors, string? Currency = null, string? Emitter = null);
public sealed record StatementPreview(IReadOnlyList<string> Headers, IReadOnlyList<StatementRow> Rows, string ContentHash);
public sealed class StatementParseException(string code) : Exception(code)
{
    public string Code { get; } = code;
}
// First non-empty records of a file as plain text, used only to propose a mapping.
public sealed record StatementSample(char Delimiter, IReadOnlyList<IReadOnlyList<string>> Rows);
public interface IBankStatementParser
{
    Task<StatementPreview> ParseAsync(Stream stream, StatementMapping mapping, int amountScale, CancellationToken cancellationToken);
    Task<StatementSample> SampleAsync(Stream stream, CancellationToken cancellationToken);
}

public sealed record WorkbookSheet(string Id, string Name);
public sealed record StatementWorkbook(IReadOnlyList<WorkbookSheet> Sheets);
public interface IWorkbookStatementParser
{
    Task<StatementWorkbook> InspectAsync(Stream stream, CancellationToken cancellationToken);
    Task<StatementPreview> ParseAsync(Stream stream, string sheetId, StatementMapping mapping, int amountScale, CancellationToken cancellationToken);
    Task<StatementSample> SampleAsync(Stream stream, string sheetId, CancellationToken cancellationToken);
}
