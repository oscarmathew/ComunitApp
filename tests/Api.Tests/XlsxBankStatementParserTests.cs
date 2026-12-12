using System.Security.Cryptography;
using ComunitApp.Application.Banking;
using ComunitApp.Infrastructure.Banking;
using Xunit;
using static ComunitApp.Api.Tests.XlsxFixture;

namespace ComunitApp.Api.Tests;

public sealed class XlsxBankStatementParserTests
{
    private static readonly StatementMapping Mapping = new(';', "dd/MM/yyyy", ',', 0, 1, 2, ReferenceColumn: 3, CurrencyColumn: 4);
    private static string Data(string amount = "-12.30", string date = "46364", string? type = null, int row = 2) => Row(row,
        Cell($"A{row}", date, type), Cell($"B{row}", "Servei fictici"), Cell($"C{row}", amount, null), Cell($"D{row}", "REF"), Cell($"E{row}", "EUR"));
    private static async Task<StatementPreview> Parse(byte[] bytes, StatementMapping? mapping = null, string sheet = "1") =>
        await new XlsxBankStatementParser().ParseAsync(new MemoryStream(bytes), sheet, mapping ?? Mapping, 2, default);
    [Fact]
    public async Task SelectionUsesOriginalBytesAndPhysicalRowsWithSharedRichStringsAndExactNumericText()
    {
        var serial = new DateOnly(2026, 12, 8).DayNumber - new DateOnly(1899, 12, 30).DayNumber;
        var bytes = Create(Header + Row(7, Cell("A7", serial.ToString(), null), Cell("B7", "0", "s"), Cell("C7", "-1.230000E+1", null), Cell("E7", "EUR")), Header + Data("-99"),
            "<si><r><t>Aigua </t></r><r><t>fictícia</t></r><rPh><t>phonetic</t></rPh></si>");
        var workbook = await new XlsxBankStatementParser().InspectAsync(new MemoryStream(bytes), default);
        Assert.Equal(2, workbook.Sheets.Count); Assert.Equal("Segon full", workbook.Sheets[1].Name);
        var parsed = await Parse(bytes); var row = Assert.Single(parsed.Rows);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)), parsed.ContentHash);
        Assert.Equal(7, row.RowNumber); Assert.Equal(new DateOnly(2026, 12, 8), row.Date);
        Assert.Equal("Aigua fictícia", row.Description); Assert.Equal("-12.3", row.Amount); Assert.Null(row.Reference); Assert.Empty(row.Errors);
        Assert.Equal("-99", Assert.Single((await Parse(bytes, sheet: "2")).Rows).Amount);
        Assert.Equal("statement.xlsx.sheet.invalid", (await Assert.ThrowsAsync<StatementParseException>(() => Parse(bytes, sheet: "3"))).Code);
    }
    [Fact]
    public async Task OptionalEmitterUsesMappedCellsAndRejectsFormulas()
    {
        var row = Row(2, Cell("A2", "08/12/2026"), Cell("B2", "Factura 712"), Cell("C2", "-12.30", null),
            Cell("E2", "EUR"), Cell("F2", "Companyia Exemple"));
        var parsed = await Parse(Create(Header + row), Mapping with { EmitterColumn = 5 });
        Assert.Equal("Companyia Exemple", Assert.Single(parsed.Rows).Emitter);
        Assert.Empty(parsed.Rows[0].Errors);
        row = row.Replace(Cell("F2", "Companyia Exemple"), "<c r=\"F2\"><f>1+2</f><v>3</v></c>");
        parsed = await Parse(Create(Header + row), Mapping with { EmitterColumn = 5 });
        Assert.Contains("statement.cell.formula", Assert.Single(parsed.Rows).Errors);
    }

    [Fact]
    public async Task ChartTabsAreNotOfferedAsBankStatementWorksheets()
    {
        var bytes = Create(Header + Data(), Header + Data(), change: entries =>
            entries["xl/_rels/workbook.xml.rels"] = entries["xl/_rels/workbook.xml.rels"].Replace(
                "Id=\"sheet1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\"",
                "Id=\"sheet1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/chartsheet\""));
        var book = await new XlsxBankStatementParser().InspectAsync(new MemoryStream(bytes), default);
        Assert.Equal("2", Assert.Single(book.Sheets).Id);
    }
    [Theory]
    [InlineData("1", false, "1900-01-01")]
    [InlineData("59", false, "1900-02-28")]
    [InlineData("61", false, "1900-03-01")]
    [InlineData("0", true, "1904-01-01")]
    [InlineData("1E0", true, "1904-01-02")]
    [InlineData("60", false, null)]
    [InlineData("0", false, null)]
    [InlineData("46364.5", false, null)]
    public async Task ExcelDateSystemsAreExplicitAndFictionalOrFractionalDatesAreRejected(string serial, bool date1904, string? expected)
    {
        var row = Assert.Single((await Parse(Create(Header + Data(date: serial), date1904: date1904))).Rows);
        Assert.Equal(expected is null ? null : DateOnly.Parse(expected), row.Date);
        Assert.Equal(expected is null, row.Errors.Contains("statement.date.invalid"));
    }
    [Theory]
    [InlineData("-1.2300000000000E1", "-12.3")]
    [InlineData("-.01", "-0.01")]
    [InlineData("-99999999999999999999999999.99", "-99999999999999999999999999.99")]
    [InlineData("-12.301", null)]
    [InlineData("-1.2300000000000001E1", null)]
    [InlineData("1E100", null)]
    [InlineData("NaN", null)]
    public async Task NumericAmountsNeverUseBinaryFloatingPointOrRoundAwayExcessPrecision(string numeric, string? expected)
    {
        var row = Assert.Single((await Parse(Create(Header + Data(numeric)))).Rows);
        Assert.Equal(expected, row.Amount); Assert.Equal(expected is null, row.Errors.Contains("statement.amount.invalid"));
    }
    [Fact]
    public async Task TextDatesDecimalsIsoDatesAndSeparateSparseDebitCreditUseTheSameNormalizationAsCsv()
    {
        var rows = Header + Row(2, Cell("A2", "2026-12-08", "d"), Cell("B2", "Servei"), Cell("C2", "12,30"), Cell("E2", "EUR"));
        var parsed = await Parse(Create(rows), Mapping with { OutflowsAreNegative = false });
        Assert.Equal("-12.3", Assert.Single(parsed.Rows).Amount); Assert.Empty(parsed.Rows[0].Errors);
        rows = Row(1, Cell("A1", "08/12/2026"), Cell("B1", "Servei"), Cell("C1", "12.30", null));
        var split = Mapping with { HasHeader = false, AmountColumn = null, DebitColumn = 2, CreditColumn = 3, ReferenceColumn = null, CurrencyColumn = null };
        // Missing credit cells represent blanks, not missing CSV columns.
        rows += Row(3, Cell("A3", "08/12/2026"), Cell("B3", "Abonament"), Cell("D3", "2.50", null));
        parsed = await Parse(Create(rows), split); Assert.Equal("-12.3", parsed.Rows[0].Amount); Assert.Equal("2.5", parsed.Rows[1].Amount);
        Assert.All(parsed.Rows, row => Assert.Empty(row.Errors));
    }
    [Theory]
    [InlineData("<f>1+2</f><v>-12.30</v>", null, "statement.cell.formula")]
    [InlineData("<v>#VALUE!</v>", "e", "statement.cell.invalid")]
    [InlineData("<v>999</v>", "s", "statement.cell.invalid")]
    [InlineData("<v>1</v>", "b", "statement.cell.invalid")]
    public async Task FormulasCachedResultsErrorsAndInvalidSharedStringsCannotBecomeExpenses(string content, string? type, string code)
    {
        var row = Row(2, Cell("A2", "08/12/2026"), Cell("B2", "Servei"), $"<c r=\"C2\"{(type is null ? "" : $" t=\"{type}\"")}>{content}</c>", Cell("E2", "EUR"));
        var parsed = await Parse(Create(Header + row)); Assert.Contains(code, parsed.Rows[0].Errors); Assert.Null(parsed.Rows[0].Amount);
    }
    [Theory]
    [InlineData("dtd", "statement.xlsx.invalid")]
    [InlineData("external", "statement.xlsx.unsupported")]
    [InlineData("macro", "statement.xlsx.unsupported")]
    [InlineData("traversal", "statement.xlsx.invalid")]
    [InlineData("duplicate", "statement.xlsx.limits")]
    [InlineData("huge", "statement.xlsx.limits")]
    [InlineData("entries", "statement.xlsx.limits")]
    [InlineData("hidden", "statement.xlsx.sheet.invalid")]
    public async Task UnsupportedOrUnboundedPackagesAreRejectedWithoutResolvingAnyExternalResource(string attack, string expected)
    {
        var bytes = Create(Header + Data(), change: entries =>
        {
            if (attack == "dtd") entries["xl/workbook.xml"] = "<!DOCTYPE workbook [<!ENTITY x SYSTEM 'file:///nonexistent-test-only'>]>" + entries["xl/workbook.xml"].Replace("Extracte fictici", "&x;");
            if (attack == "external") entries["xl/_rels/workbook.xml.rels"] = entries["xl/_rels/workbook.xml.rels"].Replace("Target=", "TargetMode=\"External\" Target=");
            if (attack == "macro") entries["xl/vbaProject.bin"] = "fictional";
            if (attack == "traversal") entries["_rels/.rels"] = entries["_rels/.rels"].Replace("xl/workbook.xml", "../../outside.xml");
            if (attack == "duplicate") entries["XL/workbook.xml"] = entries["xl/workbook.xml"];
            if (attack == "huge") entries["unused.xml"] = new string('x', 16 * 1024 * 1024 + 1);
            if (attack == "entries") for (var i = 0; i < 256; i++) entries["part" + i + ".xml"] = "<x/>";
            if (attack == "hidden") entries["xl/workbook.xml"] = entries["xl/workbook.xml"].Replace("sheetId=", "state=\"hidden\" sheetId=");
        });
        Assert.Equal(expected, (await Assert.ThrowsAsync<StatementParseException>(() => new XlsxBankStatementParser().InspectAsync(new MemoryStream(bytes), default))).Code);
    }
    [Fact]
    public async Task SparseReferencesRowsColumnsResourceBoundsAndCancellationAreValidated()
    {
        var invalid = Create(Header + Row(2, Cell("A3", "08/12/2026")));
        await Assert.ThrowsAsync<StatementParseException>(() => Parse(invalid));
        invalid = Create(Header + Row(2, Cell("CW2", "outside supported columns")));
        Assert.Equal("statement.columns.tooMany", (await Assert.ThrowsAsync<StatementParseException>(() => Parse(invalid))).Code);
        invalid = Create(Header + string.Concat(Enumerable.Range(2, 10_001).Select(i => Data(row: i))));
        Assert.Equal("statement.rows.tooMany", (await Assert.ThrowsAsync<StatementParseException>(() => Parse(invalid))).Code);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new XlsxBankStatementParser().InspectAsync(new MemoryStream(Create(Header + Data())), new CancellationToken(true)));
        Assert.Equal("statement.file.tooLarge", (await Assert.ThrowsAsync<StatementParseException>(() => new XlsxBankStatementParser().InspectAsync(new MemoryStream(new byte[2 * 1024 * 1024 + 1]), default))).Code);
        await Assert.ThrowsAsync<StatementParseException>(() => Parse("Not a zip archive"u8.ToArray()));
    }
}
