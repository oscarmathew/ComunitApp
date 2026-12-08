using System.Security.Cryptography;
using System.Globalization;
using System.Text;
using ComunitApp.Application.Banking;

namespace ComunitApp.Infrastructure.Banking;

public sealed class CsvBankStatementParser : IBankStatementParser
{
    public const int MaximumBytes = 2 * 1024 * 1024;
    public const int MaximumRows = 10_000;
    public const int MaximumColumns = 100;
    public const int MaximumFieldLength = 4000;
    private static readonly string[] DateFormats = ["yyyy-MM-dd", "dd/MM/yyyy", "MM/dd/yyyy", "dd-MM-yyyy"];

    public async Task<StatementPreview> ParseAsync(Stream stream, StatementMapping mapping, int amountScale, CancellationToken cancellationToken)
    {
        ValidateMapping(mapping, amountScale);
        var buffer = new byte[8192];
        using var content = new MemoryStream();
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (content.Length + read > MaximumBytes) throw new StatementParseException("statement.file.tooLarge");
            await content.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        if (content.Length == 0) throw new StatementParseException("statement.file.empty");
        content.Position = 0;
        using var reader = new StreamReader(content, new UTF8Encoding(false, true), true);
        string text;
        try { text = await reader.ReadToEndAsync(cancellationToken); }
        catch (DecoderFallbackException) { throw new StatementParseException("statement.encoding.invalid"); }
        if (text.Contains('\0')) throw new StatementParseException("statement.encoding.invalid");
        var records = ReadRecords(text, mapping.Delimiter, cancellationToken);
        if (records.Count == 0) throw new StatementParseException("statement.file.empty");
        var headers = mapping.HasHeader ? records[0].Fields : [];
        var expectedColumns = records[0].Fields.Length;
        var mappedColumns = new int?[] { mapping.DateColumn, mapping.DescriptionColumn, mapping.AmountColumn,
            mapping.DebitColumn, mapping.CreditColumn, mapping.ValueDateColumn, mapping.ReferenceColumn, mapping.CurrencyColumn }
            .Where(column => column.HasValue).Select(column => column!.Value).ToArray();
        if (mappedColumns.Any(column => column >= expectedColumns)) throw new StatementParseException("statement.mapping.columnsMissing");
        var start = mapping.HasHeader ? 1 : 0;
        if (records.Count - start > MaximumRows) throw new StatementParseException("statement.rows.tooMany");
        if (records.Count == start) throw new StatementParseException("statement.rows.empty");
        var rows = new List<StatementRow>();
        for (var index = start; index < records.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fields = records[index].Fields;
            var errors = new List<string>();
            if (fields.Length != expectedColumns) errors.Add("statement.columns.inconsistent");
            string Field(int? column) => column.HasValue && column.Value < fields.Length ? fields[column.Value].Trim() : string.Empty;
            if (mappedColumns.Any(column => column >= fields.Length)) errors.Add("statement.columns.missing");
            var date = ParseDate(Field(mapping.DateColumn), mapping.DateFormat);
            if (!date.HasValue) errors.Add("statement.date.invalid");
            DateOnly? valueDate = null;
            if (mapping.ValueDateColumn.HasValue && Field(mapping.ValueDateColumn).Length > 0)
            {
                valueDate = ParseDate(Field(mapping.ValueDateColumn), mapping.DateFormat);
                if (!valueDate.HasValue) errors.Add("statement.valueDate.invalid");
            }
            var description = Field(mapping.DescriptionColumn);
            if (description.Length is 0 or > 1000) errors.Add("statement.description.invalid");
            decimal? amount;
            if (mapping.AmountColumn.HasValue)
            {
                amount = ParseAmount(Field(mapping.AmountColumn), mapping.DecimalSeparator, amountScale);
                if (amount.HasValue && !mapping.OutflowsAreNegative) amount = -amount.Value;
            }
            else
            {
                var debitText = Field(mapping.DebitColumn); var creditText = Field(mapping.CreditColumn);
                var debit = debitText.Length == 0 ? 0m : ParseAmount(debitText, mapping.DecimalSeparator, amountScale);
                var credit = creditText.Length == 0 ? 0m : ParseAmount(creditText, mapping.DecimalSeparator, amountScale);
                amount = debit.HasValue && credit.HasValue && debit >= 0 && credit >= 0 && (debit == 0 || credit == 0)
                    ? credit.Value - debit.Value : null;
                if (debitText.Length == 0 && creditText.Length == 0) amount = null;
            }
            if (!amount.HasValue) errors.Add("statement.amount.invalid");
            var reference = Field(mapping.ReferenceColumn);
            if (reference.Length > 200) errors.Add("statement.reference.invalid");
            rows.Add(new(records[index].Number, date, valueDate, description, amount?.ToString("0.############################", CultureInfo.InvariantCulture),
                reference.Length == 0 ? null : reference, errors.Distinct().ToArray(), mapping.CurrencyColumn.HasValue ? Field(mapping.CurrencyColumn) : null));
        }
        return new(headers, rows, Convert.ToHexString(SHA256.HashData(content.GetBuffer().AsSpan(0, (int)content.Length))));
    }

    private static DateOnly? ParseDate(string text, string format) =>
        DateOnly.TryParseExact(text, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static decimal? ParseAmount(string text, char separator, int scale)
    {
        if (text.Length == 0) return null;
        var digits = text.AsSpan();
        if (digits[0] is '-' or '+') digits = digits[1..];
        var parts = digits.ToString().Split(separator);
        if (parts.Length is < 1 or > 2 || parts[0].Length == 0 || parts.Any(part => part.Length == 0 || part.Any(c => c is < '0' or > '9'))) return null;
        if (parts.Length == 2 && parts[1].Length > scale) return null;
        // Bound before decimal.TryParse: .NET otherwise rounds excessive significant digits.
        if (parts.Sum(part => part.Length) > 28) return null;
        var normalized = separator == ',' ? text.Replace(',', '.') : text;
        return decimal.TryParse(normalized, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static void ValidateMapping(StatementMapping mapping, int scale)
    {
        var columns = new int?[] { mapping.DateColumn, mapping.DescriptionColumn, mapping.AmountColumn, mapping.DebitColumn,
            mapping.CreditColumn, mapping.ValueDateColumn, mapping.ReferenceColumn, mapping.CurrencyColumn }.Where(column => column.HasValue).Select(column => column!.Value).ToArray();
        if (scale is < 0 or > 6 || mapping.Delimiter is not (';' or ',' or '\t') || mapping.DecimalSeparator is not ('.' or ',') ||
            !DateFormats.Contains(mapping.DateFormat) || columns.Any(column => column is < 0 or >= MaximumColumns) || columns.Distinct().Count() != columns.Length ||
            (mapping.AmountColumn.HasValue ? mapping.DebitColumn.HasValue || mapping.CreditColumn.HasValue : !mapping.DebitColumn.HasValue || !mapping.CreditColumn.HasValue))
            throw new StatementParseException("statement.mapping.invalid");
    }

    private sealed record CsvRecord(int Number, string[] Fields);

    private static List<CsvRecord> ReadRecords(string text, char delimiter, CancellationToken cancellationToken)
    {
        var records = new List<CsvRecord>(); var recordNumber = 0; var fields = new List<string>(); var field = new StringBuilder();
        var quoted = false; var closedQuote = false; var started = false;
        void FinishField()
        {
            fields.Add(field.ToString()); field.Clear(); closedQuote = false; started = false;
            if (fields.Count > MaximumColumns) throw new StatementParseException("statement.columns.tooMany");
        }
        void FinishRecord()
        {
            FinishField();
            recordNumber++;
            if (fields.Any(value => value.Length > 0)) records.Add(new(recordNumber, fields.ToArray()));
            fields.Clear();
            if (records.Count > MaximumRows + 1) throw new StatementParseException("statement.rows.tooMany");
        }
        for (var index = 0; index < text.Length; index++)
        {
            if (index % 8192 == 0) cancellationToken.ThrowIfCancellationRequested();
            var character = text[index];
            if (quoted)
            {
                if (character == '"')
                {
                    if (index + 1 < text.Length && text[index + 1] == '"') { field.Append('"'); index++; }
                    else { quoted = false; closedQuote = true; }
                }
                else field.Append(character);
            }
            else if (character == delimiter) FinishField();
            else if (character is '\r' or '\n')
            {
                if (character == '\r' && index + 1 < text.Length && text[index + 1] == '\n') index++;
                FinishRecord();
            }
            else if (closedQuote) throw new StatementParseException("statement.csv.invalid");
            else if (character == '"')
            {
                if (started) throw new StatementParseException("statement.csv.invalid");
                quoted = true; started = true;
            }
            else { started = true; field.Append(character); }
            if (field.Length > MaximumFieldLength) throw new StatementParseException("statement.field.tooLong");
        }
        if (quoted) throw new StatementParseException("statement.csv.invalid");
        if (started || closedQuote || fields.Count > 0 || field.Length > 0) FinishRecord();
        return records;
    }
}
