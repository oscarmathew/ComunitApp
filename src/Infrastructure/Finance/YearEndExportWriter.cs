using System.Globalization;
using System.IO.Compression;
using System.Text;
using ComunitApp.Application.Finance;
using static ComunitApp.Infrastructure.Finance.CsvCells;

namespace ComunitApp.Infrastructure.Finance;

// No payer names, IBANs or contact data: receipts are identified by property as saved at closure.
public sealed class YearEndExportWriter : IYearEndExportWriter
{
    internal const string Unavailable = "No disponible";

    public byte[] Write(YearEndExport export)
    {
        var review = export.Review;
        var accounts = review.Accounts.ToDictionary(a => a.Id, a => a.Name);
        // A fixed entry time keeps repeated exports of the same snapshot byte-identical.
        var stamp = new DateTimeOffset(review.End.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            Add(zip, stamp, "resum.csv", Summary(export));
            Add(zip, stamp, "comptes.csv", Csv(["Compte", "Moviments", "Pendents de conciliar", "Errors", "Errors sense data",
                "Saldo confirmat a la fi (EUR)", "Revisió del saldo"], review.Accounts.Select(a => new[]
                {
                    SafeText(a.Name), Number(a.Movements), Number(a.Pending), Number(a.Errors), Number(a.UndatedErrors),
                    Money(a.ConfirmedBalance), a.BalanceRevision is { } revision ? Number(revision) : Unavailable,
                })));
            Add(zip, stamp, "despeses.csv", Csv(["ID", "Data", "Categoria", "Descripció", "Origen", "Import (EUR)",
                "Pendent de pagar a la fi (EUR)"], export.Expenses.Select(e => new[]
                {
                    Id(e.Id), Date(e.Date), SafeText(e.Category), SafeText(e.Description), Origin(e.Origin),
                    Money(e.Amount), Money(e.Remaining),
                })));
            Add(zip, stamp, "rebuts.csv", Csv(["ID", "Tipus", "Versió", "Finca", "Venciment", "Import (EUR)",
                "Pendent de cobrar a la fi (EUR)"], export.Receipts.Select(r => new[]
                {
                    Id(r.Id), Kind(r.Kind), r.Version is { } version ? Number(version) : "", SafeText(r.Property),
                    Date(r.DueDate), Money(r.Amount), Money(r.Remaining),
                })));
            Add(zip, stamp, "moviments.csv", Csv(["ID", "Compte", "Fila", "Data", "Data valor", "Import (EUR)", "Concepte",
                "Referència", "Emissor"], export.Movements.Select(m => new[]
                {
                    Id(m.Id), SafeText(accounts.GetValueOrDefault(m.Account) ?? Unavailable), Number(m.RowNumber),
                    Date(m.Date), Date(m.ValueDate), Money(m.Amount), SafeText(m.Description), SafeText(m.Reference ?? ""),
                    SafeText(m.Emitter ?? ""),
                })));
            Add(zip, stamp, "traca.csv", Csv(["Tipus", "Moviment", "Data bancària", "Període", "Destí", "ID destí",
                "Import (EUR)", "Registrat (UTC)", "Desfet (UTC)", "Motiu", "Registrat després del tancament"],
                export.Trace.Select(t => new[]
                {
                    Event(t.Kind), Id(t.Movement), Date(t.BankDate), Period(t.BankDate, review), Target(t.Target),
                    Id(t.TargetId), Money(t.Amount), Instant(t.RecordedAt), t.UndoneAt is { } undone ? Instant(undone) : "",
                    SafeText(t.Reason ?? ""), AfterClosure(t, review.Closure),
                })));
        }
        return output.ToArray();
    }

    private static string[][] Summary(YearEndExport export)
    {
        var review = export.Review;
        var closure = review.Closure;
        return
        [
            ["Camp", "Valor"],
            ["Comunitat", SafeText(export.Community)],
            ["Inici", Date(review.Start)],
            ["Fi", Date(review.End)],
            ["Estat", export.Provisional ? "Provisional: exercici obert, les dades poden canviar" : "Tancat"],
            ["Versió aprovada del pressupost", review.ApprovedVersion is { } approved ? Number(approved) : Unavailable],
            ["Última versió del pressupost", Number(review.LatestVersion)],
            ["Acord de tancament", closure is null ? "" : SafeText(closure.Agreement)],
            ["Tancat per", closure is null ? "" : SafeText(export.ClosedBy ?? Unavailable)],
            ["Tancat el (UTC)", closure is null ? "" : Instant(closure.RecordedAt)],
            ["Empremta", review.Fingerprint],
            ["Despeses (EUR)", Money(review.Totals.Expenses)],
            ["Pendent de pagar a la fi (EUR)", Money(review.Totals.Payable)],
            ["Emès (EUR)", Money(review.Totals.Issued)],
            ["Pendent de cobrar a la fi (EUR)", Money(review.Totals.Receivable)],
            ["Ajustos d’exercicis anteriors (EUR)", Money(review.Totals.PriorAdjustments)],
        ];
    }

    private static string[][] Csv(string[] header, IEnumerable<string[]> rows) => [header, .. rows];

    private static void Add(ZipArchive zip, DateTimeOffset stamp, string name, string[][] rows)
    {
        var text = new StringBuilder("\uFEFF");
        foreach (var row in rows) Line(text, row);
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = stamp;
        using var stream = entry.Open();
        stream.Write(Encoding.UTF8.GetBytes(text.ToString()));
    }

    private static string Money(string? amount) => amount is null ? Unavailable : amount.Replace('.', ',');
    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static string Id(Guid id) => id.ToString("D");
    private static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Date(DateOnly? date) => date is { } value ? Date(value) : Unavailable;
    private static string Instant(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string Origin(string? origin) => origin switch
    {
        "Manual" => "Manual",
        "Statement" => "Extracte",
        "SupplierCredit" => "Abonament de proveïdor",
        "PriorAdjustment" => "Ajust d’exercici anterior",
        null => Unavailable,
        _ => SafeText(origin),
    };

    private static string Kind(string kind) => kind == "Ordinary" ? "Quota ordinària" : kind == "Assessment" ? "Derrama" : SafeText(kind);

    private static string Target(string target) => target == "Expense" ? "Despesa" : Kind(target);

    private static string Event(string kind) => kind switch
    {
        "ExpensePayment" => "Pagament de despesa",
        "SupplierCredit" => "Abonament de proveïdor",
        "ReceiptPayment" => "Cobrament de rebut",
        "BankReturn" => "Devolució de rebut",
        _ => SafeText(kind),
    };

    private static string Period(DateOnly? bankDate, YearEndReview review) => bankDate switch
    {
        null => Unavailable,
        { } date when date < review.Start => "Anterior a l’exercici",
        { } date when date > review.End => "Posterior a l’exercici",
        _ => "Dins l’exercici",
    };

    private static string AfterClosure(YearEndTraceLine line, YearEndClosure? closure) => closure is null ? "" :
        line.RecordedAt > closure.RecordedAt || line.UndoneAt > closure.RecordedAt ? "Sí" : "No";
}
