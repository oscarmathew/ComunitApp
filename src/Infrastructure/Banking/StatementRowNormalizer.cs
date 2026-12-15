using System.Globalization;
using ComunitApp.Application.Banking;
namespace ComunitApp.Infrastructure.Banking;

internal sealed record StatementRecord(int Number, string[] Fields, IReadOnlyList<string>? Errors = null);
internal static class StatementRowNormalizer
{
    private const int MaximumRows = CsvBankStatementParser.MaximumRows;
    public static StatementPreview Normalize(IReadOnlyList<StatementRecord> records, StatementMapping mapping,
        int amountScale, string hash, bool sparse, CancellationToken cancellationToken)
    {
        if (records.Count == 0) throw new StatementParseException("statement.file.empty");
        if (mapping.SkipRows > 0)
        {
            // Leading title/account lines of some bank exports; row numbers keep pointing at the original file.
            if (records.Count <= mapping.SkipRows) throw new StatementParseException("statement.rows.empty");
            records = records.Skip(mapping.SkipRows).ToList();
        }
        var headers = mapping.HasHeader ? records[0].Fields : [];
        var expectedColumns = sparse ? records.Max(record => record.Fields.Length) : records[0].Fields.Length;
        var mappedColumns = new int?[] { mapping.DateColumn, mapping.DescriptionColumn, mapping.AmountColumn,
            mapping.DebitColumn, mapping.CreditColumn, mapping.ValueDateColumn, mapping.ReferenceColumn, mapping.CurrencyColumn, mapping.EmitterColumn }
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
            var errors = records[index].Errors?.ToList() ?? [];
            if (!sparse && fields.Length != expectedColumns) errors.Add("statement.columns.inconsistent");
            string Field(int? column) => column.HasValue && column.Value < fields.Length ? fields[column.Value].Trim() : string.Empty;
            if (!sparse && mappedColumns.Any(column => column >= fields.Length)) errors.Add("statement.columns.missing");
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
            var emitter = Field(mapping.EmitterColumn);
            if (emitter.Length > 200) errors.Add("statement.emitter.invalid");
            rows.Add(new(records[index].Number, date, valueDate, description, amount?.ToString("0.############################", CultureInfo.InvariantCulture),
                reference.Length == 0 ? null : reference, errors.Distinct().ToArray(), mapping.CurrencyColumn.HasValue ? Field(mapping.CurrencyColumn) : null, emitter.Length is > 0 and <= 200 ? emitter : null));
        }
        return new(headers, rows, hash);
    }

    private static DateOnly? ParseDate(string text, string format) =>
        DateOnly.TryParseExact(text, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static decimal? ParseAmount(string text, char separator, int scale)
    {
        if (text.Length == 0) return null;
        var digits = text.AsSpan();
        if (digits[0] is '-' or '+') digits = digits[1..];
        text = RemoveGrouping(text, digits.ToString(), separator);
        digits = text.AsSpan();
        if (digits.Length > 0 && digits[0] is '-' or '+') digits = digits[1..];
        var parts = digits.ToString().Split(separator);
        if (parts.Length is < 1 or > 2 || parts[0].Length == 0 || parts.Any(part => part.Length == 0 || part.Any(c => c is < '0' or > '9'))) return null;
        if (parts.Length == 2 && parts[1].Length > scale) return null;
        // Bound before decimal.TryParse: .NET otherwise rounds excessive significant digits.
        if (parts.Sum(part => part.Length) > 28) return null;
        var normalized = separator == ',' ? text.Replace(',', '.') : text;
        return decimal.TryParse(normalized, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    // Accepts the opposite separator as thousands grouping only in strict 1.234.567,89 form. A single group
    // without decimals (1.234) stays ambiguous, so it is left untouched and rejected later.
    private static string RemoveGrouping(string text, string unsigned, char separator)
    {
        var grouping = separator == ',' ? '.' : ',';
        if (!unsigned.Contains(grouping)) return text;
        var halves = unsigned.Split(separator);
        if (halves.Length > 2) return text;
        var groups = halves[0].Split(grouping);
        var strict = groups[0].Length is >= 1 and <= 3 && groups[0].All(char.IsAsciiDigit) &&
            groups.Skip(1).All(group => group.Length == 3 && group.All(char.IsAsciiDigit));
        if (!strict || (halves.Length == 1 && groups.Length < 3)) return text;
        var sign = text.Length > unsigned.Length ? text[..1] : "";
        return sign + string.Concat(groups) + (halves.Length == 2 ? separator + halves[1] : "");
    }

}
