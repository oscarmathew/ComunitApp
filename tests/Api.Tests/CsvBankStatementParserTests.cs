using System.Text;
using ComunitApp.Application.Banking;
using ComunitApp.Infrastructure.Banking;
using Xunit;
namespace ComunitApp.Api.Tests;
public sealed class CsvBankStatementParserTests
{
    private static StatementMapping Mapping => new(';', "dd/MM/yyyy", ',', 0, 1, 2, ReferenceColumn: 3);
    private static Task<StatementPreview> Parse(string csv, StatementMapping? mapping = null, int scale = 2) =>
        new CsvBankStatementParser().ParseAsync(new MemoryStream(Encoding.UTF8.GetBytes(csv)), mapping ?? Mapping, scale, default);
    [Fact]
    public async Task ReadsQuotedMultilineFieldsAndPreservesExactSignedAmountsAndZero()
    {
        var result = await Parse("Data;Concepte;Import;Referencia\r\n08/12/2026;\"Aigua; \"\"edifici\"\"\nQuota\";-12,34;REF-1\r\n09/12/2026;Comissio;0;\r\n");
        Assert.Equal(2, result.Rows.Count); Assert.Equal("-12.34", result.Rows[0].Amount);
        Assert.Equal(new DateOnly(2026, 12, 8), result.Rows[0].Date); Assert.Contains("edifici", result.Rows[0].Description);
        Assert.Contains('\n', result.Rows[0].Description); Assert.Empty(result.Rows[0].Errors);
        Assert.Equal("0", result.Rows[1].Amount); Assert.Null(result.Rows[1].Reference);
    }
    [Theory]
    [InlineData("-1,001")][InlineData("1.234")][InlineData("1e2")][InlineData("1,234")][InlineData("NaN")]
    [InlineData("1.23,45")][InlineData("1.2345,67")][InlineData("1..234,56")][InlineData("1.234,56,7")][InlineData(".234,56")]
    [InlineData("12345678901234567890123456789")]
    public async Task RejectsExcessDecimalsGroupingExponentsAndSilentDecimalRounding(string amount)
    {
        var row = Assert.Single((await Parse("Date;Description;Amount;Reference\n08/12/2026;Test;" + amount + ";\n")).Rows);
        Assert.Null(row.Amount); Assert.Contains("statement.amount.invalid", row.Errors);
    }
    [Theory]
    [InlineData(',', "1.234,56", "1234.56")][InlineData(',', "-1.234,56", "-1234.56")][InlineData(',', "+12.345.678,9", "12345678.9")]
    [InlineData(',', "1.234.567", "1234567")][InlineData('.', "1,234.56", "1234.56")][InlineData('.', "-1,234,567.50", "-1234567.5")]
    public async Task AcceptsStrictThousandsGroupingOfTheOppositeSeparator(char decimalSeparator, string amount, string expected)
    {
        var row = Assert.Single((await Parse("Date;Description;Amount;Reference\n08/12/2026;Test;" + amount + ";\n", Mapping with { DecimalSeparator = decimalSeparator })).Rows);
        Assert.Empty(row.Errors); Assert.Equal(expected, row.Amount);
    }

    [Fact]
    public async Task FallsBackToWindows1252ButStillRejectsUndefinedBytes()
    {
        var encoding = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
        var bytes = encoding.GetBytes("Data;Concepte;Import;Refer\u00e8ncia\n08/12/2026;Comunitat \u00e7\u00f1 \u20ac;-1.234,50;R\n");
        var result = await new CsvBankStatementParser().ParseAsync(new MemoryStream(bytes), Mapping, 2, default);
        var row = Assert.Single(result.Rows);
        Assert.Equal("Refer\u00e8ncia", result.Headers[3]); Assert.Equal("Comunitat \u00e7\u00f1 \u20ac", row.Description); Assert.Equal("-1234.5", row.Amount);
        var undefined = await Assert.ThrowsAsync<StatementParseException>(() => new CsvBankStatementParser().ParseAsync(new MemoryStream([0x41, 0x81, 0x3b]), Mapping, 2, default));
        Assert.Equal("statement.encoding.invalid", undefined.Code);
    }

    [Fact]
    public async Task DateOrderIsExplicitAndInvalidRowsDoNotPreventReviewOfOtherRows()
    {
        var result = await Parse("Date;Description;Amount;Reference\n01/02/2026;Test;-1,20;R\n31/02/2026;Test;-2,30;R\n");
        Assert.Equal(new DateOnly(2026, 2, 1), result.Rows[0].Date); Assert.Empty(result.Rows[0].Errors);
        Assert.Contains("statement.date.invalid", result.Rows[1].Errors);
        Assert.Equal(2, result.Rows.Count); // Identical references never discard a legitimate row.
    }
    [Fact]
    public async Task SupportsExplicitDebitCreditAndRejectsAmbiguousBothSidedAmounts()
    {
        var mapping = new StatementMapping(';', "yyyy-MM-dd", '.', 0, 1, null, 2, 3);
        var result = await Parse("Date;Description;Debit;Credit\n2026-12-08;Test;12.34;\n2026-12-08;Test;;2.10\n2026-12-08;Test;1;2\n", mapping);
        Assert.Equal("-12.34", result.Rows[0].Amount); Assert.Equal("2.1", result.Rows[1].Amount);
        Assert.Contains("statement.amount.invalid", result.Rows[2].Errors);
    }
    [Fact]
    public async Task RepeatedChargesRemainSeparateAndOutflowConventionIsExplicit()
    {
        var mapping = Mapping with { OutflowsAreNegative = false };
        var result = await Parse("Date;Description;Amount;Reference\n08/12/2026;Test;10;REF\n08/12/2026;Test;10;REF\n", mapping);
        Assert.Equal(2, result.Rows.Count); Assert.All(result.Rows, row => Assert.Equal("-10", row.Amount));
    }
    [Theory]
    [InlineData("Date;Description;Amount;Reference\n08/12/2026;\"Unclosed;-1;R")]
    [InlineData("Date;Description;Amount;Reference\n08/12/2026;\"Closed\"junk;-1;R")]
    public async Task RejectsMalformedCsvInsteadOfGuessing(string csv) =>
        Assert.Equal("statement.csv.invalid", (await Assert.ThrowsAsync<StatementParseException>(() => Parse(csv))).Code);
    [Fact]
    public async Task EnforcesBoundariesAndRequiresIndependentColumns()
    {
        Assert.Equal("statement.mapping.invalid", (await Assert.ThrowsAsync<StatementParseException>(() => Parse("x", Mapping with { DescriptionColumn = 0 }))).Code);
        Assert.Equal("statement.file.tooLarge", (await Assert.ThrowsAsync<StatementParseException>(() => Parse(new string('x', CsvBankStatementParser.MaximumBytes + 1)))).Code);
        Assert.Equal("statement.field.tooLong", (await Assert.ThrowsAsync<StatementParseException>(() => Parse(new string('x', CsvBankStatementParser.MaximumFieldLength + 1)))).Code);
    }
    [Fact]
    public async Task HandlesUtf8BomAndReportsMissingOptionalColumnsInsteadOfSilentlyLosingReferences()
    {
        var result = await Parse("\uFEFFDate;Description;Amount;Reference\n08/12/2026;Test;-1,20;R\n");
        Assert.Equal("Date", result.Headers[0]); Assert.Empty(Assert.Single(result.Rows).Errors);
        var invalid = await Assert.ThrowsAsync<StatementParseException>(() => Parse("Date;Description;Amount;Reference\n08/12/2026;Test;-1,20;R\n", Mapping with { ReferenceColumn = 4 }));
        Assert.Equal("statement.mapping.columnsMissing", invalid.Code);
        var shorter = await Parse("Date;Description;Amount;Reference\n08/12/2026;Test;-1,20\n");
        Assert.Contains("statement.columns.missing", Assert.Single(shorter.Rows).Errors);
    }
    [Fact]
    public async Task BoundsDataRowsWithAndWithoutAHeaderAndRejectsInvalidEncoding()
    {
        var data = string.Concat(Enumerable.Repeat("08/12/2026;Test;-1;R\n", CsvBankStatementParser.MaximumRows));
        Assert.Equal(CsvBankStatementParser.MaximumRows, (await Parse(data, Mapping with { HasHeader = false })).Rows.Count);
        Assert.Equal("statement.rows.tooMany", (await Assert.ThrowsAsync<StatementParseException>(() => Parse(data + "08/12/2026;Test;-1;R\n", Mapping with { HasHeader = false }))).Code);
        var invalid = await Assert.ThrowsAsync<StatementParseException>(() => new CsvBankStatementParser().ParseAsync(new MemoryStream([0xc3, 0x28, 0x00]), Mapping, 2, default));
        Assert.Equal("statement.encoding.invalid", invalid.Code);
    }
    [Fact]
    public async Task HonorsCancellationBeforeReadingAndNeverUsesFloatingPointNormalization()
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new CsvBankStatementParser().ParseAsync(new MemoryStream(Encoding.UTF8.GetBytes("x")), Mapping, 2, cancellation.Token));
        var exact = Assert.Single((await Parse("Date;Description;Amount;Reference\n08/12/2026;Test;-9999999999999999999999,999999;R\n", scale: 6)).Rows);
        Assert.Empty(exact.Errors); Assert.Equal("-9999999999999999999999.999999", exact.Amount);
    }

    [Fact]
    public async Task SourceRecordNumbersRemainTraceableWhenEmptyRecordsAreSkipped()
    {
        var row = Assert.Single((await Parse("\nDate;Description;Amount;Reference\n\n08/12/2026;Test;-1;R\n")).Rows);
        Assert.Equal(4, row.RowNumber);
    }

}
