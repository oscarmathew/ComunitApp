using System.Text.Json;
using ComunitApp.Application.Banking;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class StatementLayoutSuggesterTests
{
    private static StatementSample Sample(params string[][] rows) => new(';', rows);

    [Fact]
    public void RecognisesCatalanHeaderAndSkipsBankPreamble()
    {
        var result = StatementLayoutSuggester.Suggest(Sample(
            ["Extracte de compte"],
            ["IBAN", "ES00 0000 0000 0000 0000 0000"],
            ["Data", "Concepte", "Import", "Saldo"],
            ["02/01/2025", "Quota gener", "-120,50", "1000,00"],
            ["03/01/2025", "Rebut llum", "-45,10", "954,90"]));

        Assert.Equal("high", result.Confidence);
        var mapping = result.Mapping!;
        Assert.Equal(2, mapping.SkipRows);
        Assert.True(mapping.HasHeader);
        Assert.Equal((0, 1, 2), (mapping.DateColumn, mapping.DescriptionColumn, mapping.AmountColumn));
        Assert.Equal("dd/MM/yyyy", mapping.DateFormat);
        Assert.Equal(',', mapping.DecimalSeparator);
        Assert.Equal(["Data", "Concepte", "Import", "Saldo"], result.Headers);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void RecognisesSeparateDebitAndCreditColumns()
    {
        var result = StatementLayoutSuggester.Suggest(Sample(
            ["Fecha", "Concepto", "Cargo", "Abono", "Saldo"],
            ["2025-01-02", "Recibo", "10.00", "", "90.00"],
            ["2025-01-03", "Ingreso", "", "25.50", "115.50"]));

        var mapping = result.Mapping!;
        Assert.Null(mapping.AmountColumn);
        Assert.Equal((2, 3), (mapping.DebitColumn, mapping.CreditColumn));
        Assert.Equal("yyyy-MM-dd", mapping.DateFormat);
        Assert.Equal('.', mapping.DecimalSeparator);
        Assert.Equal(0, mapping.SkipRows);
    }

    [Fact]
    public void FallsBackToValueShapeWhenThereIsNoHeader()
    {
        var result = StatementLayoutSuggester.Suggest(Sample(
            ["Banc Exemple"],
            ["02/01/2025", "Quota gener veïnat", "-120,50"],
            ["03/01/2025", "Rebut aigua", "-45,10"]));

        var mapping = result.Mapping!;
        Assert.False(mapping.HasHeader);
        Assert.Equal(1, mapping.SkipRows);
        Assert.Equal((0, 1, 2), (mapping.DateColumn, mapping.DescriptionColumn, mapping.AmountColumn));
        Assert.NotEqual("high", result.Confidence);
    }

    [Fact]
    public void AcceptsExcelSerialDates()
    {
        var result = StatementLayoutSuggester.Suggest(Sample(
            ["Data", "Concepte", "Import"],
            ["45658", "Quota", "-10,00"],
            ["45659", "Rebut", "-20,00"]));

        Assert.NotNull(result.Mapping);
        Assert.NotEqual("none", result.Confidence);
    }

    [Fact]
    public void AcceptsThousandsSeparatorsWithoutWarning()
    {
        var result = StatementLayoutSuggester.Suggest(Sample(
            ["Data", "Concepte", "Import"],
            ["02/01/2025", "Quota", "-1.234,50"],
            ["03/01/2025", "Rebut", "-20,00"]));

        Assert.DoesNotContain("statement.suggest.thousandsSeparator", result.Warnings);
        Assert.Equal(',', result.Mapping!.DecimalSeparator);
    }

    [Fact]
    public void PrefersDayFirstWhenDatesAreAmbiguous()
    {
        var result = StatementLayoutSuggester.Suggest(Sample(
            ["Data", "Concepte", "Import"],
            ["01/02/2025", "Quota", "-10,00"],
            ["03/04/2025", "Rebut", "-20,00"]));

        Assert.Equal("dd/MM/yyyy", result.Mapping!.DateFormat);
    }

    [Fact]
    public void ChoosesMonthFirstWhenOnlyThatFormatFits()
    {
        var result = StatementLayoutSuggester.Suggest(Sample(
            ["Date", "Description", "Amount"],
            ["01/22/2025", "Fee", "-10.00"],
            ["02/25/2025", "Bill", "-20.00"]));

        Assert.Equal("MM/dd/yyyy", result.Mapping!.DateFormat);
        Assert.Equal('.', result.Mapping.DecimalSeparator);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TooFewRowsGiveNoSuggestion(int count)
    {
        var rows = Enumerable.Range(0, count).Select(_ => new[] { "Data", "Concepte", "Import" }).ToArray();
        var result = StatementLayoutSuggester.Suggest(Sample(rows));

        Assert.Null(result.Mapping);
        Assert.Equal("none", result.Confidence);
        Assert.Contains("statement.suggest.tooFewRows", result.Warnings);
    }

    [Fact]
    public void UnrecognisableContentGivesNoSuggestion()
    {
        var result = StatementLayoutSuggester.Suggest(Sample(
            ["alfa", "beta", "gamma"],
            ["un", "dos", "tres"],
            ["quatre", "cinc", "sis"]));

        Assert.Null(result.Mapping);
        Assert.Equal("none", result.Confidence);
    }

    [Fact]
    public void SuggestedMappingIsValidAndKeepsLegacyJsonWhenNoRowsAreSkipped()
    {
        var result = StatementLayoutSuggester.Suggest(Sample(
            ["Data", "Concepte", "Import"],
            ["02/01/2025", "Quota", "-10,00"],
            ["03/01/2025", "Rebut", "-20,00"]));

        var mapping = result.Mapping!;
        Assert.True(mapping.IsValid());
        Assert.Equal(0, mapping.SkipRows);
        Assert.DoesNotContain("skipRows", JsonSerializer.Serialize(mapping), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("skipRows", JsonSerializer.Serialize(mapping with { SkipRows = 2 }), StringComparison.OrdinalIgnoreCase);
    }
}
