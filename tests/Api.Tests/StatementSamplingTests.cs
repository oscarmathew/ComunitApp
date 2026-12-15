using System.Text;
using ComunitApp.Application.Banking;
using ComunitApp.Infrastructure.Banking;
using Xunit;
using static ComunitApp.Api.Tests.XlsxFixture;

namespace ComunitApp.Api.Tests;

public sealed class StatementSamplingTests
{
    private static MemoryStream Utf8(string text) => new(Encoding.UTF8.GetBytes(text));

    [Theory]
    [InlineData(';', "Data;Concepte;Import\n02/01/2025;Quota;-10,00\n03/01/2025;Rebut;-20,00\n")]
    [InlineData(',', "Date,Description,Amount\n2025-01-02,Fee,-10.00\n2025-01-03,Bill,-20.00\n")]
    [InlineData('\t', "Date\tDescription\tAmount\n2025-01-02\tFee\t-10.00\n2025-01-03\tBill\t-20.00\n")]
    public async Task CsvSampleDetectsTheDelimiter(char delimiter, string csv)
    {
        var sample = await new CsvBankStatementParser().SampleAsync(Utf8(csv), default);

        Assert.Equal(delimiter, sample.Delimiter);
        Assert.Equal(3, sample.Rows.Count);
        Assert.Equal(3, sample.Rows[0].Count);
    }

    [Fact]
    public async Task CsvSampleKeepsBankPreambleRowsAndRejectsUnreadableFiles()
    {
        var sample = await new CsvBankStatementParser().SampleAsync(
            Utf8("Extracte de compte\nData;Concepte;Import\n02/01/2025;Quota;-10,00\n03/01/2025;Rebut;-20,00\n"), default);
        Assert.Equal("Extracte de compte", sample.Rows[0][0]);

        var error = await Assert.ThrowsAsync<StatementParseException>(() =>
            new CsvBankStatementParser().SampleAsync(Utf8("només una columna\naltra línia\n"), default));
        Assert.Equal("statement.suggest.unreadable", error.Code);
    }

    [Fact]
    public async Task CsvSkipRowsDropsPreambleBeforeTheHeader()
    {
        var mapping = new StatementMapping(';', "dd/MM/yyyy", ',', 0, 1, 2, SkipRows: 2);
        var result = await new CsvBankStatementParser().ParseAsync(
            Utf8("Extracte de compte\nIBAN;ES00\nData;Concepte;Import\n02/01/2025;Quota;-10,00\n"), mapping, 2, default);

        var row = Assert.Single(result.Rows);
        Assert.Equal(new DateOnly(2025, 1, 2), row.Date);
        Assert.Equal("-10", row.Amount);
        Assert.Empty(row.Errors);
    }

    [Fact]
    public async Task CsvSkipRowsBeyondTheFileIsRejected()
    {
        var mapping = new StatementMapping(';', "dd/MM/yyyy", ',', 0, 1, 2, SkipRows: 5);
        var error = await Assert.ThrowsAsync<StatementParseException>(() =>
            new CsvBankStatementParser().ParseAsync(Utf8("Data;Concepte;Import\n02/01/2025;Quota;-10,00\n"), mapping, 2, default));

        Assert.Equal("statement.rows.empty", error.Code);
    }

    // Keep in sync with STATEMENT_TEMPLATE_CSV and STATEMENT_TEMPLATE_MAPPING in frontend/src/app/statement-mapping.ts.
    [Fact]
    public async Task FixedTemplateFileParsesWithTheTemplateMapping()
    {
        const string template = "\uFEFFData;Concepte;Import;Referència\r\n2025-01-31;Exemple de concepte;-120.50;REF-001\r\n";
        var mapping = new StatementMapping(';', "yyyy-MM-dd", '.', 0, 1, 2, ReferenceColumn: 3, HasHeader: true);

        var result = await new CsvBankStatementParser().ParseAsync(Utf8(template), mapping, 2, default);

        var row = Assert.Single(result.Rows);
        Assert.Equal(new DateOnly(2025, 1, 31), row.Date);
        Assert.Equal("Exemple de concepte", row.Description);
        Assert.Equal("-120.5", row.Amount);
        Assert.Equal("REF-001", row.Reference);
        Assert.Empty(row.Errors);
    }

    private static byte[] WorkbookWithPreamble() => Create(
        Row(1, Cell("A1", "Extracte de compte")) +
        Row(2, Cell("A2", "Data"), Cell("B2", "Concepte"), Cell("C2", "Import")) +
        Row(3, Cell("A3", "08/12/2026"), Cell("B3", "Quota"), Cell("C3", "-12.30", null)));

    [Fact]
    public async Task XlsxSampleReturnsCellTextIncludingPreamble()
    {
        var sample = await new XlsxBankStatementParser().SampleAsync(new MemoryStream(WorkbookWithPreamble()), "1", default);

        Assert.Equal(3, sample.Rows.Count);
        Assert.Equal("Extracte de compte", sample.Rows[0][0]);
        Assert.Equal(["Data", "Concepte", "Import"], sample.Rows[1].Take(3));
    }

    [Fact]
    public async Task XlsxSkipRowsKeepsPhysicalRowNumbers()
    {
        var mapping = new StatementMapping(';', "dd/MM/yyyy", ',', 0, 1, 2, SkipRows: 1);
        var result = await new XlsxBankStatementParser().ParseAsync(new MemoryStream(WorkbookWithPreamble()), "1", mapping, 2, default);

        var row = Assert.Single(result.Rows);
        Assert.Equal(3, row.RowNumber);
        Assert.Equal(new DateOnly(2026, 12, 8), row.Date);
        Assert.Empty(row.Errors);
    }

    [Fact]
    public async Task XlsxSampleRejectsUnknownSheets()
    {
        var error = await Assert.ThrowsAsync<StatementParseException>(() =>
            new XlsxBankStatementParser().SampleAsync(new MemoryStream(WorkbookWithPreamble()), "9", default));

        Assert.Equal("statement.xlsx.sheet.invalid", error.Code);
    }
}
