using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ComunitApp.Application.Banking;

public sealed record StatementLayoutSuggestion(StatementMapping? Mapping, string Confidence,
    IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> PreviewRows, IReadOnlyList<string> Warnings);

// Proposes a mapping from the first rows of a file. It never imports anything and has no
// bank-specific rules: it recognises generic column titles (ca/es/en) and, failing that, the
// shape of the values. The operator always reviews the result before preparing the file.
public static partial class StatementLayoutSuggester
{
    public const int SampleRows = 60;
    private const int HeaderSearchRows = 40;
    private const int PreviewCount = 3;
    // Order is the tie-break: day-first wins when a sample cannot tell dd/MM from MM/dd.
    private static readonly string[] DateFormats = ["dd/MM/yyyy", "yyyy-MM-dd", "dd-MM-yyyy", "MM/dd/yyyy"];

    private enum Role { Date, ValueDate, Description, Amount, Debit, Credit, Balance, Reference, Currency, Emitter }

    public static StatementLayoutSuggestion Suggest(StatementSample sample)
    {
        var rows = sample.Rows.Take(SampleRows).Select(row => (IReadOnlyList<string>)row.Select(cell => cell.Trim()).ToArray()).ToArray();
        var warnings = new List<string>();
        var none = new StatementLayoutSuggestion(null, "none", [], [], warnings);
        if (rows.Length < 2) { warnings.Add("statement.suggest.tooFewRows"); return none; }

        var (headerIndex, roles) = FindHeader(rows);
        var hasHeader = headerIndex >= 0;
        var start = hasHeader ? headerIndex + 1 : FirstDataRow(rows);
        if (start < 0 || start >= rows.Length) { warnings.Add("statement.suggest.noData"); return none; }
        var data = rows.Skip(start).ToArray();
        var width = rows.Max(row => row.Count);
        string Cell(IReadOnlyList<string> row, int column) => column < row.Count ? row[column] : "";

        var columns = new Dictionary<Role, int>(roles);
        var byContent = false;

        bool Free(int column) => !columns.ContainsValue(column);
        double Share(int column, Func<string, bool> test)
        {
            var values = data.Select(row => Cell(row, column)).Where(value => value.Length > 0).ToArray();
            return values.Length == 0 ? 0 : (double)values.Count(test) / values.Length;
        }

        if (!columns.ContainsKey(Role.Date))
        {
            var column = Enumerable.Range(0, width).FirstOrDefault(c => Free(c) && Share(c, IsDateLike) >= 0.8, -1);
            if (column >= 0) { columns[Role.Date] = column; byContent = true; }
        }
        if (!columns.ContainsKey(Role.Amount) && !(columns.ContainsKey(Role.Debit) && columns.ContainsKey(Role.Credit)))
        {
            var numeric = Enumerable.Range(0, width).Where(c => Free(c) && Share(c, IsAmountLike) >= 0.8).ToArray();
            if (numeric.Length > 0)
            {
                columns[Role.Amount] = numeric[0]; byContent = true;
                // With several numeric columns the first is usually the movement and a later one the running balance.
                warnings.Add("statement.suggest.amountAssumed");
            }
        }
        if (!columns.ContainsKey(Role.Description))
        {
            var text = Enumerable.Range(0, width).Where(c => Free(c) && Share(c, value => !IsDateLike(value) && !IsAmountLike(value)) >= 0.8)
                .OrderByDescending(c => data.Average(row => (double)Cell(row, c).Length)).ToArray();
            if (text.Length > 0) { columns[Role.Description] = text[0]; byContent = true; }
        }

        var separate = !columns.ContainsKey(Role.Amount) && columns.ContainsKey(Role.Debit) && columns.ContainsKey(Role.Credit);
        if (!columns.ContainsKey(Role.Date) || !columns.ContainsKey(Role.Description) || (!columns.ContainsKey(Role.Amount) && !separate))
        {
            warnings.Add("statement.suggest.columnsNotFound");
            return none with { Headers = hasHeader ? rows[headerIndex] : [] };
        }

        var dateColumns = new[] { Role.Date, Role.ValueDate }.Where(columns.ContainsKey).Select(role => columns[role]).ToArray();
        var amountColumns = (separate ? [columns[Role.Debit], columns[Role.Credit]] : new[] { columns[Role.Amount] });
        var amountValues = amountColumns.SelectMany(column => data.Select(row => Cell(row, column))).Where(value => value.Length > 0).ToArray();
        var dateValues = dateColumns.SelectMany(column => data.Select(row => Cell(row, column))).Where(value => value.Length > 0).ToArray();

        var dateFormat = DateFormats.Select((format, order) => (format, order, hits: dateValues.Count(value => DateOnly.TryParseExact(value, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))))
            .OrderByDescending(item => item.hits).ThenBy(item => item.order).First();
        var serials = dateValues.Count(IsSerialDate);
        var datesOk = dateValues.Length > 0 && (double)(dateFormat.hits + serials) / dateValues.Length >= 0.8;
        if (!datesOk) warnings.Add("statement.suggest.dateFormatUnknown");
        var amountsOk = amountValues.Length > 0 && (double)amountValues.Count(IsAmountLike) / amountValues.Length >= 0.8;
        if (!amountsOk) warnings.Add("statement.suggest.amountFormatUnknown");
        if (amountValues.Any(value => ThousandsPattern().IsMatch(value))) warnings.Add("statement.suggest.thousandsSeparator");

        var commas = amountValues.Count(value => CommaDecimalPattern().IsMatch(value));
        var dots = amountValues.Count(value => DotDecimalPattern().IsMatch(value));
        var decimalSeparator = dots > commas ? '.' : ',';
        var outflowsAreNegative = true;
        if (!separate && amountValues.Length > 0 && !amountValues.Any(value => value.StartsWith('-')))
            warnings.Add("statement.suggest.signUnknown");

        // Mapping columns are 0-based, like the sample; the UI converts to 1-based.
        int? Optional(Role role) => columns.TryGetValue(role, out var column) ? column : null;
        var mapping = new StatementMapping(sample.Delimiter, datesOk || serials > 0 ? dateFormat.format : "dd/MM/yyyy", decimalSeparator,
            columns[Role.Date], columns[Role.Description], separate ? null : columns[Role.Amount],
            separate ? columns[Role.Debit] : null, separate ? columns[Role.Credit] : null,
            Optional(Role.ValueDate), Optional(Role.Reference), outflowsAreNegative, hasHeader, Optional(Role.Currency),
            Optional(Role.Emitter), hasHeader ? headerIndex : start);
        if (!mapping.IsValid()) { warnings.Add("statement.suggest.columnsNotFound"); return none; }

        var confidence = hasHeader && !byContent && datesOk && amountsOk && warnings.Count == 0 ? "high"
            : datesOk && amountsOk ? "medium" : "low";
        return new(mapping, confidence, hasHeader ? rows[headerIndex] : [], data.Take(PreviewCount).ToArray(), warnings);
    }

    private static (int Index, Dictionary<Role, int> Roles) FindHeader(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var best = (Index: -1, Roles: new Dictionary<Role, int>(), Score: 1);
        for (var index = 0; index < Math.Min(rows.Count - 1, HeaderSearchRows); index++)
        {
            var roles = new Dictionary<Role, int>();
            for (var column = 0; column < rows[index].Count; column++)
                if (RoleOf(rows[index][column]) is { } role && !roles.ContainsKey(role)) roles[role] = column;
            // Balance titles are recognised only so they are not mistaken for the amount.
            var score = roles.Keys.Count(role => role is Role.Date or Role.Description or Role.Amount or Role.Debit or Role.Credit);
            if (score > best.Score) best = (index, roles, score);
        }
        best.Roles.Remove(Role.Balance);
        return (best.Index, best.Roles);
    }

    private static int FirstDataRow(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        for (var index = 0; index < rows.Count; index++)
            if (rows[index].Any(IsDateLike) && rows[index].Any(IsAmountLike)) return index;
        return -1;
    }

    private static Role? RoleOf(string title)
    {
        var text = Normalize(title);
        if (text.Length == 0 || text.Length > 40) return null;
        bool Has(params string[] words) => words.Any(text.Contains);
        if (Has("datavalor", "fechavalor", "valuedate", "fvalor", "datadevalor", "fechadevalor")) return Role.ValueDate;
        if (Has("saldo", "balance")) return Role.Balance;
        if (Has("carrec", "cargo", "debe", "debit", "retirada", "sortida", "salida", "withdrawal")) return Role.Debit;
        if (Has("abonament", "abono", "haber", "credit", "ingres", "entrada", "deposit")) return Role.Credit;
        if (Has("moneda", "divisa", "currency")) return Role.Currency;
        if (Has("ordenant", "ordenante", "emissor", "emisor", "pagador", "remitent", "remitente", "originator", "payer", "sender")) return Role.Emitter;
        if (Has("referencia", "reference")) return Role.Reference;
        if (Has("concepte", "concepto", "descripcio", "descripcion", "detall", "detalle", "moviment", "movimiento", "description", "details", "narrative", "memo")) return Role.Description;
        if (Has("data", "fecha", "date")) return Role.Date;
        if (Has("import", "amount", "quantitat", "cantidad")) return Role.Amount;
        return null;
    }

    private static string Normalize(string value)
    {
        var builder = new StringBuilder();
        foreach (var character in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(character)) builder.Append(char.ToLowerInvariant(character));
        }
        return builder.ToString();
    }

    private static bool IsDateLike(string value) =>
        DateFormats.Any(format => DateOnly.TryParseExact(value, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) || IsSerialDate(value);

    // Excel stores dates as day counts; 25569 is 1970-01-01 and 73050 is 2099-12-31.
    private static bool IsSerialDate(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var days) && days is >= 25569 and <= 73050;

    private static bool IsAmountLike(string value) =>
        AmountPattern().IsMatch(value) || ThousandsPattern().IsMatch(value);

    [GeneratedRegex(@"^[+-]?\d+([.,]\d+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex AmountPattern();
    [GeneratedRegex(@"^[+-]?\d{1,3}(\.\d{3})+(,\d+)?$|^[+-]?\d{1,3}(,\d{3})+(\.\d+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex ThousandsPattern();
    [GeneratedRegex(@",\d{1,2}$", RegexOptions.CultureInvariant)]
    private static partial Regex CommaDecimalPattern();
    [GeneratedRegex(@"\.\d{1,2}$", RegexOptions.CultureInvariant)]
    private static partial Regex DotDecimalPattern();
}
