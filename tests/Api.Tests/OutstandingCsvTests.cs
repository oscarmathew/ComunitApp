using System.Text;
using ComunitApp.Application.Finance;
using ComunitApp.Infrastructure.Finance;
using Xunit;

namespace ComunitApp.Api.Tests;

public sealed class OutstandingCsvTests
{
    [Fact]
    public void ProtectsEveryFreeTextColumnAndPreservesCentsAndFlags()
    {
        var row = new OutstandingReceipt(Guid.NewGuid(), Guid.NewGuid(), "Assessment", "=x", " \uFEFF@a;\"b\"",
            new(2026, 12, 1), "+1", "99.99", "0.01", true, true);
        var bytes = new OutstandingCsvWriter().Write(new([row], 1, 5000, false, 1, "0.01", new(2026, 12, 14)));
        var lines = Encoding.UTF8.GetString(bytes).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("\uFEFF", lines[0]);
        Assert.Equal("\"2026-12-14\";\"'=x\";\"' \uFEFF@a;\"\"b\"\"\";\"Derrama\";\"'+1\";\"2026-12-01\";\"99,99\";\"0,01\";\"Sí\";\"Sí\"", lines[1]);
    }
}
