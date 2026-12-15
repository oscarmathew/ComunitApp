using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using ComunitApp.Application.Banking;

namespace ComunitApp.Infrastructure.Banking;

public sealed partial class XlsxBankStatementParser : IWorkbookStatementParser
{
    private const int MaximumSheets = 20;
    private const int MaximumCells = 250_000;
    private const int MaximumSharedStrings = 100_000;
    private sealed record Sheet(string Id, string Name, string Path);
    private sealed record Workbook(IReadOnlyList<Sheet> Sheets, bool Date1904, string? SharedStrings);

    public Task<StatementWorkbook> InspectAsync(Stream stream, CancellationToken ct) => Protect(async () =>
    {
        using var package = await XlsxStatementPackage.OpenAsync(stream, ct);
        var book = await ReadWorkbookAsync(package, ct);
        return new StatementWorkbook(book.Sheets.Select(sheet => new WorkbookSheet(sheet.Id, sheet.Name)).ToArray());
    });
    public Task<StatementPreview> ParseAsync(Stream stream, string sheetId, StatementMapping mapping, int amountScale, CancellationToken ct) => Protect(async () =>
    {
        if (amountScale is < 0 or > 6 || !mapping.IsValid()) throw new StatementParseException("statement.mapping.invalid");
        using var package = await XlsxStatementPackage.OpenAsync(stream, ct);
        var book = await ReadWorkbookAsync(package, ct);
        var sheet = book.Sheets.SingleOrDefault(sheet => sheet.Id == sheetId) ?? throw new StatementParseException("statement.xlsx.sheet.invalid");
        var strings = book.SharedStrings is null ? [] : await ReadStringsAsync(package, book.SharedStrings, ct);
        var records = await ReadSheetAsync(package, sheet.Path, strings, book.Date1904, mapping, ct);
        return StatementRowNormalizer.Normalize(records, mapping, amountScale, package.Hash, true, ct);
    });
    public Task<StatementSample> SampleAsync(Stream stream, string sheetId, CancellationToken ct) => Protect(async () =>
    {
        using var package = await XlsxStatementPackage.OpenAsync(stream, ct);
        var book = await ReadWorkbookAsync(package, ct);
        var sheet = book.Sheets.SingleOrDefault(sheet => sheet.Id == sheetId) ?? throw new StatementParseException("statement.xlsx.sheet.invalid");
        var strings = book.SharedStrings is null ? [] : await ReadStringsAsync(package, book.SharedStrings, ct);
        var records = await ReadSheetAsync(package, sheet.Path, strings, book.Date1904, null, ct);
        return new StatementSample(';', records.Take(StatementLayoutSuggester.SampleRows)
            .Select(record => (IReadOnlyList<string>)record.Fields).ToArray());
    });
    internal static Task<List<StatementRecord>> ReadTextColumnsAsync(Stream file, CancellationToken ct) => Protect(async () =>
    {
        using var package = await XlsxStatementPackage.OpenAsync(file, ct);
        var book = await ReadWorkbookAsync(package, ct);
        if (book.Sheets.Count != 1) throw new StatementParseException("category.file.singleSheet");
        var strings = book.SharedStrings is null ? [] : await ReadStringsAsync(package, book.SharedStrings, ct);
        return await ReadSheetAsync(package, book.Sheets.Single().Path, strings, book.Date1904, null, ct);
    });

    private static async Task<T> Protect<T>(Func<Task<T>> read)
    {
        try { return await read(); }
        catch (Exception error) when (error is InvalidDataException or XmlException or FormatException or OverflowException or ArgumentException)
        { throw XlsxStatementPackage.Invalid(); }
    }
    private static async Task<Workbook> ReadWorkbookAsync(XlsxStatementPackage package, CancellationToken ct)
    {
        // Reject external relationships without following any URI, even in unrelated parts.
        foreach (var part in package.RelationshipParts) await package.ReadRelationshipsAsync(part, ct);
        var types = await package.MetadataAsync("[Content_Types].xml", ct);
        XNamespace contentNs = "http://schemas.openxmlformats.org/package/2006/content-types";
        if (types.Root?.Name != contentNs + "Types") throw XlsxStatementPackage.Invalid();
        if (types.Root.Elements().Any(item =>
            ((string?)item.Attribute("ContentType")) is string type &&
            (type.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase) || type.Contains("vbaProject", StringComparison.OrdinalIgnoreCase) || type.Contains("activeX", StringComparison.OrdinalIgnoreCase))))
            throw new StatementParseException("statement.xlsx.unsupported");
        var roots = await package.ReadRelationshipsAsync("_rels/.rels", ct);
        var office = roots.Where(r => XlsxStatementPackage.RelationshipType(r.Type, "officeDocument")).ToArray();
        if (office.Length != 1) throw XlsxStatementPackage.Invalid();
        var workbookPath = XlsxStatementPackage.Resolve("", office[0].Target);
        var contentType = types.Root.Elements(contentNs + "Override").Where(t => (string?)t.Attribute("PartName") == "/" + workbookPath).ToArray();
        if (contentType.Length != 1 || (string?)contentType[0].Attribute("ContentType") != "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")
            throw new StatementParseException("statement.xlsx.unsupported");
        var workbook = await package.MetadataAsync(workbookPath, ct); var ns = workbook.Root?.Name.Namespace;
        if (ns is null || !XlsxStatementPackage.SpreadsheetNamespace(ns) || workbook.Root!.Name.LocalName != "workbook") throw XlsxStatementPackage.Invalid();
        var date1904 = (string?)workbook.Root.Element(ns + "workbookPr")?.Attribute("date1904");
        if (date1904 is not (null or "0" or "1" or "true" or "false")) throw XlsxStatementPackage.Invalid();
        var links = await package.ReadRelationshipsAsync(XlsxStatementPackage.RelationshipsFor(workbookPath), ct);
        var sheets = new List<Sheet>(); var ids = new HashSet<string>(StringComparer.Ordinal); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var allSheets = workbook.Root.Element(ns + "sheets")?.Elements(ns + "sheet").ToArray() ?? [];
        if (allSheets.Length is 0 or > MaximumSheets) throw new StatementParseException("statement.xlsx.limits");
        foreach (var item in allSheets)
        {
            var id = (string?)item.Attribute("sheetId"); var name = (string?)item.Attribute("name");
            var relationAttributes = item.Attributes().Where(a => a.Name.LocalName == "id" &&
                (a.Name.NamespaceName == "http://schemas.openxmlformats.org/officeDocument/2006/relationships" || a.Name.NamespaceName == "http://purl.oclc.org/ooxml/officeDocument/relationships")).ToArray();
            if (relationAttributes.Length != 1) throw XlsxStatementPackage.Invalid();
            var relation = relationAttributes[0].Value;
            if (!uint.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number == 0 || !ids.Add(id!) ||
                string.IsNullOrWhiteSpace(name) || name.Length > 100 || !names.Add(name)) throw XlsxStatementPackage.Invalid();
            var link = links.SingleOrDefault(r => r.Id == relation);
            if (link is null) throw XlsxStatementPackage.Invalid();
            if (XlsxStatementPackage.RelationshipType(link.Type, "chartsheet")) continue;
            if (!XlsxStatementPackage.RelationshipType(link.Type, "worksheet")) throw new StatementParseException("statement.xlsx.unsupported");
            if ((string?)item.Attribute("state") is "hidden" or "veryHidden") continue;
            if ((string?)item.Attribute("state") is not (null or "visible")) throw XlsxStatementPackage.Invalid();
            sheets.Add(new(id!, name, XlsxStatementPackage.Resolve(workbookPath, link.Target)));
        }
        if (sheets.Count == 0) throw new StatementParseException("statement.xlsx.sheet.invalid");
        var shared = links.Where(r => XlsxStatementPackage.RelationshipType(r.Type, "sharedStrings")).ToArray();
        if (shared.Length > 1) throw XlsxStatementPackage.Invalid();
        return new(sheets, date1904 is "1" or "true", shared.Length == 0 ? null : XlsxStatementPackage.Resolve(workbookPath, shared[0].Target));
    }
    private static async Task<List<string>> ReadStringsAsync(XlsxStatementPackage package, string path, CancellationToken ct)
    {
        using var reader = package.Reader(path);
        await reader.MoveToContentAsync();
        var ns = XNamespace.Get(reader.NamespaceURI);
        if (reader.LocalName != "sst" || !XlsxStatementPackage.SpreadsheetNamespace(ns)) throw XlsxStatementPackage.Invalid();
        var strings = new List<string>();
        while (await reader.ReadAsync())
        {
            ct.ThrowIfCancellationRequested();
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "si" || reader.NamespaceURI != ns.NamespaceName) continue;
            using var subtree = reader.ReadSubtree();
            var element = await XElement.LoadAsync(subtree, LoadOptions.PreserveWhitespace, ct);
            strings.Add(Text(element, ns));
            if (strings.Count > MaximumSharedStrings) throw new StatementParseException("statement.xlsx.limits");
        }
        return strings;
    }
    private static string Text(XElement element, XNamespace ns)
    {
        var text = new StringBuilder();
        foreach (var part in element.Descendants(ns + "t").Where(t => !t.Ancestors(ns + "rPh").Any()))
        {
            text.Append(part.Value);
            if (text.Length > CsvBankStatementParser.MaximumFieldLength) throw new StatementParseException("statement.field.tooLong");
        }
        return text.ToString();
    }
    private static async Task<List<StatementRecord>> ReadSheetAsync(XlsxStatementPackage package, string path,
        IReadOnlyList<string> strings, bool date1904, StatementMapping? mapping, CancellationToken ct)
    {
        using var reader = package.Reader(path);
        await reader.MoveToContentAsync(); var ns = XNamespace.Get(reader.NamespaceURI);
        if (reader.LocalName != "worksheet" || !XlsxStatementPackage.SpreadsheetNamespace(ns)) throw XlsxStatementPackage.Invalid();
        var records = new List<StatementRecord>(); var lastRow = 0; var rowElements = 0; var cells = 0; var inData = false; var dataSeen = false;
        var mapped = mapping is null ? new HashSet<int>() : new int?[] { mapping.DateColumn, mapping.DescriptionColumn, mapping.AmountColumn, mapping.DebitColumn, mapping.CreditColumn,
            mapping.ReferenceColumn, mapping.ValueDateColumn, mapping.CurrencyColumn, mapping.EmitterColumn }.Where(c => c.HasValue).Select(c => c!.Value).ToHashSet();
        while (await reader.ReadAsync())
        {
            ct.ThrowIfCancellationRequested();
            if (reader.NamespaceURI == ns.NamespaceName && reader.LocalName == "sheetData" && reader.Depth == 1)
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (dataSeen) throw XlsxStatementPackage.Invalid();
                    dataSeen = true; inData = !reader.IsEmptyElement;
                }
                else if (reader.NodeType == XmlNodeType.EndElement) inData = false;
                continue;
            }
            if (!inData || reader.NodeType != XmlNodeType.Element || reader.LocalName != "row" || reader.NamespaceURI != ns.NamespaceName || reader.Depth != 2) continue;
            if (++rowElements > 20_002) throw new StatementParseException("statement.xlsx.limits");
            using var subtree = reader.ReadSubtree();
            var row = await XElement.LoadAsync(subtree, LoadOptions.PreserveWhitespace, ct);
            var rowNumber = row.Attribute("r") is null ? lastRow + 1 : int.Parse(row.Attribute("r")!.Value, NumberStyles.None, CultureInfo.InvariantCulture);
            if (rowNumber <= lastRow || rowNumber > 1_048_576) throw XlsxStatementPackage.Invalid();
            lastRow = rowNumber;
            var values = new SortedDictionary<int, string>(); var errors = new HashSet<string>(); var lastColumn = -1;
            var header = mapping?.HasHeader == true && records.Count == mapping.SkipRows;
            foreach (var cell in row.Elements(ns + "c"))
            {
                ct.ThrowIfCancellationRequested();
                if (++cells > MaximumCells) throw new StatementParseException("statement.xlsx.limits");
                var column = cell.Attribute("r") is null ? lastColumn + 1 : Column(cell.Attribute("r")!.Value, rowNumber);
                if (column <= lastColumn) throw XlsxStatementPackage.Invalid();
                lastColumn = column;
                var raw = cell.Element(ns + "v")?.Value ?? ""; var type = (string?)cell.Attribute("t"); var value = raw;
                var error = "";
                if (cell.Element(ns + "f") is not null) { value = ""; error = "statement.cell.formula"; }
                else if (type == "s")
                {
                    if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index >= 0 && index < strings.Count) value = strings[index];
                    else { value = ""; error = "statement.cell.invalid"; }
                }
                else if (type == "inlineStr") value = Text(cell, ns);
                else if (type is not (null or "n" or "str" or "d")) { value = ""; error = "statement.cell.invalid"; }
                if (value.Length > CsvBankStatementParser.MaximumFieldLength) throw new StatementParseException("statement.field.tooLong");
                if (column >= CsvBankStatementParser.MaximumColumns)
                {
                    if (value.Length > 0 || error.Length > 0) throw new StatementParseException("statement.columns.tooMany");
                    continue;
                }
                if ((mapping is null || mapped.Contains(column)) && error.Length > 0) errors.Add(error);
                if (mapping is not null && !header && value.Length > 0 && mapped.Contains(column))
                {
                    var date = column == mapping.DateColumn || column == mapping.ValueDateColumn;
                    if (type is null or "n")
                    {
                        var number = ExactNumber(value.Trim());
                        if (date) value = SerialDate(number, date1904)?.ToString(mapping.DateFormat, CultureInfo.InvariantCulture) ?? value;
                        else if (column == mapping.AmountColumn || column == mapping.DebitColumn || column == mapping.CreditColumn)
                            value = number?.Replace('.', mapping.DecimalSeparator) ?? value;
                    }
                    else if (type == "d" && date && DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var civil))
                        value = civil.ToString(mapping.DateFormat, CultureInfo.InvariantCulture);
                }
                values[column] = value;
            }
            if (values.Values.All(string.IsNullOrWhiteSpace) && errors.Count == 0) continue;
            var fields = new string[values.Count == 0 ? 0 : values.Keys.Max() + 1]; Array.Fill(fields, "");
            foreach (var (column, value) in values) fields[column] = value;
            records.Add(new(rowNumber, fields, errors.ToArray()));
            if (records.Count > CsvBankStatementParser.MaximumRows + (mapping?.HasHeader == true ? 1 : 0) + (mapping?.SkipRows ?? 0)) throw new StatementParseException("statement.rows.tooMany");
        }
        return records;
    }
    private static int Column(string reference, int row)
    {
        var split = 0; var column = 0;
        while (split < reference.Length && reference[split] is >= 'A' and <= 'Z')
        {
            column = checked(column * 26 + reference[split++] - 'A' + 1);
            if (column > 16_384) throw XlsxStatementPackage.Invalid();
        }
        if (column == 0 || !int.TryParse(reference[split..], NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number != row) throw XlsxStatementPackage.Invalid();
        return column - 1;
    }
    private static DateOnly? SerialDate(string? value, bool date1904)
    {
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var days)) return null;
        if (date1904)
            return days is >= 0 and <= 2_957_003 ? new DateOnly(1904, 1, 1).AddDays(days) : null;
        if (days is < 1 or > 2_958_465 or 60) return null;
        return new DateOnly(1899, 12, 31).AddDays(days > 60 ? days - 1 : days);
    }
    // OOXML stores numeric cells as invariant decimal/scientific text. Expand exactly,
    // discard representation-only trailing zeroes, never pass through double/float.
    private static string? ExactNumber(string text)
    {
        if (text.Length > 128 || !NumberPattern().IsMatch(text)) return null;
        var negative = text.StartsWith('-'); var unsigned = text.TrimStart('+', '-');
        var exponentIndex = unsigned.IndexOfAny(['e', 'E']);
        var exponent = exponentIndex < 0 ? 0 : int.Parse(unsigned[(exponentIndex + 1)..], CultureInfo.InvariantCulture);
        var mantissa = exponentIndex < 0 ? unsigned : unsigned[..exponentIndex];
        var dot = mantissa.IndexOf('.'); var scale = (dot < 0 ? 0 : mantissa.Length - dot - 1) - exponent;
        var digits = mantissa.Replace(".", "").TrimStart('0');
        if (digits.Length == 0) return "0";
        while (digits.EndsWith('0')) { digits = digits[..^1]; scale--; }
        if (scale > 28 || digits.Length - scale > 28 || digits.Length > 28) return null;
        var result = scale <= 0 ? digits + new string('0', -scale) : scale >= digits.Length ? "0." + new string('0', scale - digits.Length) + digits : digits.Insert(digits.Length - scale, ".");
        return negative ? "-" + result : result;
    }
    [GeneratedRegex(@"^[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]{1,3})?$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();
}
