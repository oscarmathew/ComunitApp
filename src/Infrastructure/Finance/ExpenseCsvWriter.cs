using System.Globalization;
using System.Text;
using ComunitApp.Application.Finance;
using static ComunitApp.Infrastructure.Finance.CsvCells;

namespace ComunitApp.Infrastructure.Finance;

public sealed class ExpenseCsvWriter : IExpenseCsvWriter
{
    public byte[] Write(IReadOnlyList<ExpenseDetails> rows)
    {
        var text = new StringBuilder("\uFEFF");
        Line(text, ["Data", "Concepte", "Categoria", "Import", "Moneda", "Origen", "Identificador", "Registrada (UTC)"]);
        foreach (var row in rows)
            Line(text, [row.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), SafeText(row.Description), SafeText(row.CategoryName),
                row.Amount.Replace('.', ','), row.Currency, row.Origin switch
                {
                    "SupplierCredit" => $"Abonament de proveïdor · {row.OriginalExpense}",
                    "PriorAdjustment" => $"Ajust d’exercicis anteriors · {row.OriginalExpense}",
                    "Statement" => "Extracte revisat",
                    _ => "Alta manual"
                },
                row.Id.ToString(), row.CreatedAt.ToString("O", CultureInfo.InvariantCulture)]);
        return Encoding.UTF8.GetBytes(text.ToString());
    }
}
