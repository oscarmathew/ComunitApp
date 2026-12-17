using ComunitApp.Application.Collections;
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
}
