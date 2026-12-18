using System.Globalization;
using System.IO.Compression;
using System.Text;
using ComunitApp.Application.Finance;
using static ComunitApp.Infrastructure.Finance.CsvCells;

namespace ComunitApp.Infrastructure.Finance;

// Standard export: an explicit field list with IDs, relations, amounts, dates and configured names (community, accounts,
// categories, properties). No free text (bank concepts, descriptions, reasons, the agreement) and no people's names.
public sealed class YearEndExportWriter : IYearEndExportWriter
{
    internal const string Unavailable = "No disponible";
    private static readonly DateOnly FirstZipDate = new(1980, 1, 1), LastZipDate = new(2107, 12, 31);

    public byte[] Write(YearEndExport export)
    {
        var review = export.Review;
        var accounts = review.Accounts.ToDictionary(a => a.Id, a => a.Name);
        // A fixed entry time keeps repeated exports of the same snapshot byte-identical. ZIP entries only store
        // 1980–2107, so years outside it use the nearest boundary; the CSV keeps the real dates.
        var date = review.End < FirstZipDate ? FirstZipDate : review.End > LastZipDate ? LastZipDate : review.End;
        var stamp = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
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
            Add(zip, stamp, "despeses.csv", Csv(["ID", "Data", "Categoria", "Origen", "Import (EUR)",
                "Pendent de pagar a la fi (EUR)"], export.Expenses.Select(e => new[]
                {
                    Id(e.Id), Date(e.Date), SafeText(e.Category), Origin(e.Origin), Money(e.Amount), Money(e.Remaining),
                })));
            Add(zip, stamp, "rebuts.csv", Csv(["ID", "Tipus", "Versió", "Finca", "Venciment", "Import (EUR)",
                "Pendent de cobrar a la fi (EUR)"], export.Receipts.Select(r => new[]
                {
                    Id(r.Id), Kind(r.Kind), r.Version is { } version ? Number(version) : "", SafeText(r.Property),
                    Date(r.DueDate), Money(r.Amount), Money(r.Remaining),
                })));
            Add(zip, stamp, "altres-ingressos.csv", Csv(["ID", "Moviment", "Data", "Import (EUR)"],
                (export.OtherIncomes ?? []).Select(i => new[] { Id(i.Id), Id(i.Movement), Date(i.Date), Money(i.Amount) })));
            Add(zip, stamp, "moviments.csv", Csv(["ID", "Compte", "Fila", "Data", "Data valor", "Import (EUR)", "Estat",
                "Codis d’error"], export.Movements.Select(m => new[]
                {
                    Id(m.Id), SafeText(accounts.GetValueOrDefault(m.Account) ?? Unavailable), Number(m.RowNumber),
                    Date(m.Date), Date(m.ValueDate), Money(m.Amount), m.ErrorCodes.Length == 0 ? Valid : WithErrors,
                    SafeText(m.ErrorCodes),
                })));
            Add(zip, stamp, "traca.csv", Csv(["ID de l’esdeveniment", "Acció", "Tipus", "Moviment", "Data bancària",
                "Període", "Destí", "ID destí", "Destí inclòs al ZIP", "Línia afectada", "Línia inclosa al ZIP",
                "Operació d’origen", "Import (EUR)", "Registrat (UTC)", "Registrat després del tancament"],
                export.Trace.Select(t => new[]
                {
                    Id(t.Event), Action(t.Action), Event(t.Kind), Id(t.Movement), Date(t.BankDate), Period(t.BankDate, review),
                    Target(t.Target), Id(t.TargetId), YesNo(t.TargetIncluded), Id(t.Line), YesNo(t.LineIncluded),
                    t.Origin is { } origin ? Id(origin) : "", Money(t.Amount), Instant(t.RecordedAt),
                    AfterClosure(t, review.Closure),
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
            ["Modalitat", "Estàndard: sense text lliure (conceptes, descripcions, motius ni acord) ni noms de persones"],
            ["Inici", Date(review.Start)],
            ["Fi", Date(review.End)],
            ["Estat", export.Provisional ? "Provisional: exercici obert, les dades poden canviar" : "Tancat"],
            ["Versió aprovada del pressupost", review.ApprovedVersion is { } approved ? Number(approved) : Unavailable],
            ["Última versió del pressupost", Number(review.LatestVersion)],
            ["Tancat el (UTC)", closure is null ? "" : Instant(closure.RecordedAt)],
            ["Empremta de la revisió", review.Fingerprint],
            ["Abast de l’empremta", "Cobreix la revisió: comptes, totals i línies de despeses i rebuts. No cobreix el ZIP " +
                "sencer: el nom de la comunitat, el detall dels moviments i la traça es llegeixen en exportar."],
            ["Regla dels moviments", "moviments.csv conté les files no ignorades amb data dins de l’exercici. Les «" + Valid +
                "» són els moviments de comptes.csv; les «" + WithErrors + "» són els errors i no s’han de sumar com a moviments."],
            ["Errors sense data", "Les files amb error sense data no es poden assignar a cap exercici. No surten a " +
                "moviments.csv i es compten a «Errors sense data» de comptes.csv."],
            ["Traça", "Una fila per registre i una altra per anul·lació, amb el mateix ID de l’esdeveniment. Una anul·lació " +
                "posterior afegeix una fila i no modifica les anteriors."],
            ["Despeses (EUR)", Money(review.Totals.Expenses)],
            ["Pendent de pagar a la fi (EUR)", Money(review.Totals.Payable)],
            ["Altres ingressos (EUR)", Money(review.Totals.OtherIncome)],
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

    private static string Target(string target) => target == "OtherIncome" ? "Altre ingrés" : target == "Expense" ? "Despesa" : Kind(target);

    private static string Event(string kind) => kind switch
    {
        "OtherIncome" => "Altre ingrés",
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
        line.RecordedAt > closure.RecordedAt ? "Sí" : "No";

    private const string Valid = "Vàlid", WithErrors = "Amb error";

    private static string YesNo(bool value) => value ? "Sí" : "No";

    private static string Action(string action) => action switch
    {
        "Registration" => "Registre",
        "Reversal" => "Anul·lació",
        _ => SafeText(action),
    };
}
