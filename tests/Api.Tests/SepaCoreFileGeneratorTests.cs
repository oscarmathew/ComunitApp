using System.Globalization;
using System.Text;
using System.Xml.Linq;
using ComunitApp.Application.Collections;
using ComunitApp.Infrastructure.Collections;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class SepaCoreFileGeneratorTests
{
    private static readonly XNamespace Ns = SepaCoreFileGenerator.XmlNamespace;
    private static readonly SepaCoreFileGenerator Generator = new();

    [Theory]
    [InlineData("ES8421000000661234567890")]
    [InlineData("ES7301823013579090909011")]
    public void UsesTheSelectedCreditorAccountAcrossBanks(string iban)
    {
        var xml = XDocument.Parse(Encoding.UTF8.GetString(Generator.Generate(Example() with { CreditorIban = iban })));
        Assert.All(xml.Descendants(Ns + "CdtrAcct").ToArray(), account =>
            Assert.Equal(iban, account.Descendants(Ns + "IBAN").Single().Value));
        Assert.NotEmpty(xml.Descendants(Ns + "CdtrAcct"));
    }

    [Fact]
    public void WritesCoreDebitsWithStableReferencesAndExactEuroTotals()
    {
        var file = Example();
        var result = Generator.Generate(file);
        Assert.Equal(result, Generator.Generate(file));
        Assert.False(result.AsSpan().StartsWith(Encoding.UTF8.GetPreamble()));
        var xml = XDocument.Parse(Encoding.UTF8.GetString(result));

        var root = Assert.IsType<XElement>(xml.Root).Element(Ns + "CstmrDrctDbtInitn")!;
        var header = root.Element(Ns + "GrpHdr")!;
        Assert.Equal("2", Value(header, "NbOfTxs"));
        Assert.Equal("23.50", Value(header, "CtrlSum"));
        Assert.Equal(file.Presenter.Identifier, header.Descendants(Ns + "Othr").Single().Element(Ns + "Id")!.Value);
        var groups = root.Elements(Ns + "PmtInf").ToArray();
        Assert.Equal(["RCUR", "FRST"], groups.Select(group => group.Descendants(Ns + "SeqTp").Single().Value));
        Assert.Equal(["18.25", "5.25"], groups.Select(group => Value(group, "CtrlSum")));
        Assert.All(groups, group =>
        {
            Assert.Equal("DD", Value(group, "PmtMtd"));
            Assert.Equal("1", Value(group, "NbOfTxs"));
            Assert.Equal("CORE", group.Descendants(Ns + "LclInstrm").Single().Element(Ns + "Cd")!.Value);
            Assert.Equal("2027-01-15", Value(group, "ReqdColltnDt"));
            Assert.Equal(file.Creditor.Identifier, group.Element(Ns + "CdtrSchmeId")!.Descendants(Ns + "Othr").Single().Element(Ns + "Id")!.Value);
        });

        var firstDebit = groups[0].Element(Ns + "DrctDbtTxInf")!;
        Assert.Equal("EUR", firstDebit.Element(Ns + "InstdAmt")!.Attribute("Ccy")!.Value);
        Assert.Equal("REBUT-1", firstDebit.Descendants(Ns + "EndToEndId").Single().Value);
        Assert.Equal("MANDAT-1", firstDebit.Descendants(Ns + "MndtId").Single().Value);
        Assert.Equal("2026-03-10", firstDebit.Descendants(Ns + "DtOfSgntr").Single().Value);
        Assert.Equal("Quota comunitaria de gener", firstDebit.Descendants(Ns + "Ustrd").Single().Value);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-0.01")]
    [InlineData("18.251")]
    [InlineData("1000000000")]
    public void RejectsAmountsOutsideCoreRules(string value)
    {
        var file = Example();
        var amount = decimal.Parse(value, CultureInfo.InvariantCulture);
        Assert.Throws<ArgumentException>(() => Generator.Generate(file with { Debits = [file.Debits[0] with { Amount = amount }] }));
    }

    [Fact]
    public void RejectsDuplicateReferencesInvalidBankDataAndMissingMandates()
    {
        var file = Example();
        var debit = file.Debits[0];
        Assert.Throws<ArgumentException>(() => Generator.Generate(file with { Debits = [debit, debit] }));
        Assert.Throws<ArgumentException>(() => Generator.Generate(file with { Debits = [] }));
        Assert.Throws<ArgumentException>(() => Generator.Generate(file with { CreditorIban = "ES0000000000000000000000" }));
        Assert.Throws<ArgumentException>(() => Generator.Generate(file with { Presenter = file.Presenter with { Identifier = "ES00000A00000000" } }));
        Assert.Throws<ArgumentException>(() => Generator.Generate(file with { Debits = [debit with { MandateId = "" }] }));
        Assert.Throws<ArgumentException>(() => Generator.Generate(file with { Debits = [debit with { SignedOn = file.CollectionDate }] }));
        Assert.Throws<ArgumentException>(() => Generator.Generate(file with { Debits = [debit with { EndToEndId = "REBUT//1" }] }));
    }

    [Fact]
    public void RejectsInvalidDomesticControlDigitsAndUnsupportedBbvaBranch()
    {
        var file = Example();
        var debit = file.Debits[0];
        // The international checksum is valid even though the domestic checksum is wrong.
        var domestic = Assert.Throws<ArgumentException>(() => Generator.Generate(file with
        {
            Debits = [debit with { DebtorIban = "ES0221000418099090909022" }],
        }));
        Assert.Equal("DebtorIban", domestic.ParamName);

        var branch = Assert.Throws<ArgumentException>(() =>
            Generator.Generate(file with { CreditorIban = "ES4001820000900000000000" }));
        Assert.Equal("CreditorIban", branch.ParamName);
        Assert.StartsWith("Unsupported creditor branch.", branch.Message);
    }

    private static string Value(XElement element, string tag) => element.Element(Ns + tag)!.Value;

    private static SepaDebitFile Example() => new(
        "PROVA-GENER", new DateTimeOffset(2027, 1, 10, 10, 0, 0, TimeSpan.FromHours(1)),
        new DateOnly(2027, 1, 15), new("Presentador fictici", "ES37000A00000000"),
        new("Comunitat fictícia", "ES81000B00000000"), "ES73 0182 3013 5790 9090 9011",
        [
            new("REBUT-1", "MANDAT-1", new(2026, 3, 10), SepaDebitSequence.Recurring,
                "Veïna fictícia", "ES4421000418499090909022", 18.25m, "Quota comunitària de gener"),
            new("REBUT-2", "MANDAT-2", new(2027, 1, 5), SepaDebitSequence.First,
                "Veí fictici", "ES1421000418409090909033", 5.25m, "Quota comunitària de gener"),
        ]);
}
