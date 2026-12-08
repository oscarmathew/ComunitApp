namespace ComunitApp.Application.Banking;

public sealed record StatementMapping(char Delimiter, string DateFormat, char DecimalSeparator, int DateColumn,
    int DescriptionColumn, int? AmountColumn, int? DebitColumn = null, int? CreditColumn = null,
    int? ValueDateColumn = null, int? ReferenceColumn = null, bool OutflowsAreNegative = true, bool HasHeader = true, int? CurrencyColumn = null);
public sealed record StatementRow(int RowNumber, DateOnly? Date, DateOnly? ValueDate, string Description,
    string? Amount, string? Reference, IReadOnlyList<string> Errors, string? Currency = null);
public sealed record StatementPreview(IReadOnlyList<string> Headers, IReadOnlyList<StatementRow> Rows, string ContentHash);
public sealed class StatementParseException(string code) : Exception(code)
{
    public string Code { get; } = code;
}
public interface IBankStatementParser
{
    Task<StatementPreview> ParseAsync(Stream stream, StatementMapping mapping, int amountScale, CancellationToken cancellationToken);
}
