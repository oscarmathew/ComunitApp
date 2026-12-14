using System.Globalization;
using System.Text;
using ComunitApp.Application.Finance;
using static ComunitApp.Infrastructure.Finance.CsvCells;

namespace ComunitApp.Infrastructure.Finance;

public sealed class OutstandingCsvWriter : IOutstandingCsvWriter
{
    public byte[] Write(OutstandingReport report)
    {
        var text = new StringBuilder("\uFEFF");
        Line(text, ["Data de consulta", "Finca", "Pagador", "Tipus", "Referència", "Venciment",
            "Import original (EUR)", "Pendent (EUR)", "Vençut", "Retornat"]);
        foreach (var row in report.Items)
            Line(text, [report.AsOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                SafeText(row.PropertyName), SafeText(row.PayerName), row.Kind == "Ordinary" ? "Quota ordinària" : "Derrama",
                SafeText(row.Reference ?? ""), row.DueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                row.Amount.Replace('.', ','), row.Remaining.Replace('.', ','), row.Overdue ? "Sí" : "No", row.Returned ? "Sí" : "No"]);
        return Encoding.UTF8.GetBytes(text.ToString());
    }
}
