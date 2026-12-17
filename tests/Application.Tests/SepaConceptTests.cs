using ComunitApp.Application.Collections;
using ComunitApp.Domain.Banking;
using Xunit;

namespace ComunitApp.Application.Tests;

public sealed class SepaConceptTests
{
    [Fact]
    public void NormalizesTheReceiptAndKeepsThePropertyAndPartialPaymentAtTheLimit()
    {
        var due = new DateOnly(2027, 2, 15);
        Assert.Equal("Quota febrer 2027 - 1r 1a", SepaConcept.Build(due, null, "1r 1a", false));
        Assert.Equal("Derrama rehabilitacio facana - 1r 1a",
            SepaConcept.Build(due, "rehabilitació façana", "1r 1a", false));
        var concept = SepaConcept.Build(due, new string('a', 140), "1r 1a", true);
        Assert.Equal(140, concept!.Length);
        Assert.EndsWith(" - Pagament parcial - 1r 1a", concept);
        Assert.Null(SepaConcept.Build(due, null, new string('a', 140), false));
        Assert.Null(SepaConcept.Build(due, null, "<unit>", false));
    }

    [Theory]
    [InlineData("Marcel\u00B7lí Puig", "Marcel.li Puig")]
    [InlineData("Nuria Ga\u0140la", "Nuria Gal.la")]
    [InlineData("GA\u013FLA", "GAL.LA")]
    [InlineData("Garcia & Fills SL", "Garcia i Fills SL")]
    [InlineData("Pintura l\u2019escala", "Pintura l'escala")]
    [InlineData("1\u00BA 2\u00AA", "1o 2a")]
    public void TransliteratesTheAgreedCharacters(string value, string expected) =>
        Assert.Equal(expected, SpanishSepaData.NormalizeText(value, 70));

    [Fact]
    public void RejectsUnsupportedOrTooLongTextAfterTransliteration()
    {
        Assert.Null(SpanishSepaData.NormalizeText("Comunitat € Teatre", 70));
        Assert.Null(SpanishSepaData.NormalizeText(new string('a', 69) + "\u0140", 70));
        Assert.Equal("Derrama Instal.lacio ascensor - 1r 2a",
            SepaConcept.Build(new DateOnly(2027, 2, 15), "Instal\u00B7lació ascensor", "1r 2\u00AA", false));
    }
}
