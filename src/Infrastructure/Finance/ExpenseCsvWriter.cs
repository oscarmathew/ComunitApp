using System.Globalization;
using System.Text;
using ComunitApp.Application.Finance;

namespace ComunitApp.Infrastructure.Finance;

public sealed class ExpenseCsvWriter : IExpenseCsvWriter
{
    public byte[] Write(IReadOnlyList<ExpenseDetails> rows)
    {
        var text = new StringBuilder("\uFEFF");
        Line(text, ["Data", "Concepte", "Categoria", "Import", "Moneda", "Origen", "Identificador", "Registrada (UTC)"]);
        foreach (var row in rows)
            Line(text, [row.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), SafeText(row.Description), SafeText(row.CategoryName),
                row.Amount.Replace('.', ','), row.Currency, row.Origin == "Statement" ? "Extracte revisat" : "Alta manual",
                row.Id.ToString(), row.CreatedAt.ToString("O", CultureInfo.InvariantCulture)]);
        return Encoding.UTF8.GetBytes(text.ToString());
    }
    private static void Line(StringBuilder output, IEnumerable<string> cells) => output.AppendJoin(';', cells.Select(cell => "\"" + cell.Replace("\"", "\"\"") + "\"")).Append("\r\n");
    private static string SafeText(string value)
    {
        // Quoting alone does not stop spreadsheet formula interpretation.
        var start = value.AsSpan().TrimStart();
        while (start.Length > 0 && start[0] == '\uFEFF') start = start[1..].TrimStart();
        return start.Length > 0 && start[0] is '=' or '+' or '-' or '@' ? "'" + value : value;
    }
}
