using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using ComunitApp.Application.Collections;
using ComunitApp.Domain.Expenses;

namespace ComunitApp.Infrastructure.Collections;

public sealed class BbvaSepaCoreFileGenerator : ISepaFileGenerator
{
    public const string XmlNamespace = "urn:iso:std:iso:20022:tech:xsd:pain.008.001.08";
    private static readonly XNamespace Ns = XmlNamespace;
    private const decimal MaximumDebit = 999_999_999.99m;

    public byte[] Generate(SepaDebitFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.CollectionDate == default || file.CreatedAt == default ||
            file.CollectionDate < DateOnly.FromDateTime(file.CreatedAt.DateTime))
            throw new ArgumentException("Invalid SEPA collection date.", nameof(file));

        var messageId = Reference(file.MessageId, nameof(file.MessageId), maximumLength: 30);
        var presenter = Identifier(file.Presenter.Identifier, nameof(file.Presenter));
        var creditor = Identifier(file.Creditor.Identifier, nameof(file.Creditor));
        var iban = SpanishIban(file.CreditorIban, nameof(file.CreditorIban));
        if (iban[8..12] is "0000" or "9999")
            throw new ArgumentException("Invalid BBVA receiving branch.", nameof(file.CreditorIban));
        var debits = file.Debits.ToArray();
        if (debits.Length == 0)
            throw new ArgumentException("The SEPA file requires at least one debit.", nameof(file));

        var references = new HashSet<string>(StringComparer.Ordinal);
        foreach (var debit in debits)
        {
            if (!references.Add(Reference(debit.EndToEndId, nameof(debit.EndToEndId))))
                throw new ArgumentException("Duplicate SEPA end-to-end reference.", nameof(file));
            if (debit.Amount <= 0 || debit.Amount > MaximumDebit ||
                decimal.Round(debit.Amount, 2) != debit.Amount)
                throw new ArgumentException("Invalid SEPA debit amount.", nameof(file));
            if (debit.SignedOn == default || debit.SignedOn > DateOnly.FromDateTime(file.CreatedAt.DateTime))
                throw new ArgumentException("Invalid SEPA mandate signature date.", nameof(file));
        }

        var groups = debits.GroupBy(debit => debit.Sequence).Select(group =>
        {
            var sequence = group.Key switch
            {
                SepaDebitSequence.First => "FRST",
                SepaDebitSequence.Recurring => "RCUR",
                SepaDebitSequence.Final => "FNAL",
                SepaDebitSequence.OneOff => "OOFF",
                _ => throw new ArgumentException("Invalid SEPA debit sequence.", nameof(file)),
            };
            return E("PmtInf",
                E("PmtInfId", messageId + "-" + sequence),
                E("PmtMtd", "DD"),
                E("NbOfTxs", group.Count()),
                E("CtrlSum", EuroMoney.Text(group.Sum(debit => debit.Amount))),
                E("PmtTpInf", E("SvcLvl", E("Cd", "SEPA")), E("LclInstrm", E("Cd", "CORE")), E("SeqTp", sequence)),
                E("ReqdColltnDt", Date(file.CollectionDate)),
                E("Cdtr", E("Nm", Text(file.Creditor.Name, 70, nameof(file.Creditor)))),
                Account("CdtrAcct", iban),
                Agent("CdtrAgt"),
                E("ChrgBr", "SLEV"),
                E("CdtrSchmeId", E("Id", E("PrvtId", E("Othr", E("Id", creditor), E("SchmeNm", E("Prtry", "SEPA")))))),
                group.Select(Transaction));
        });

        var document = new XDocument(E("Document", E("CstmrDrctDbtInitn",
            E("GrpHdr", E("MsgId", messageId),
                E("CreDtTm", file.CreatedAt.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)),
                E("NbOfTxs", debits.Length),
                E("CtrlSum", EuroMoney.Text(debits.Sum(debit => debit.Amount))),
                E("InitgPty", E("Nm", Text(file.Presenter.Name, 70, nameof(file.Presenter))),
                    E("Id", E("OrgId", E("Othr", E("Id", presenter)))))),
            groups)));

        using var buffer = new MemoryStream();
        using (var writer = XmlWriter.Create(buffer, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true, NewLineChars = "\n" }))
            document.Save(writer);
        return buffer.ToArray();
    }

    private static XElement Transaction(SepaDebit debit) => E("DrctDbtTxInf",
        E("PmtId", E("EndToEndId", debit.EndToEndId)),
        E("InstdAmt", new XAttribute("Ccy", EuroMoney.Currency), EuroMoney.Text(debit.Amount)),
        E("DrctDbtTx", E("MndtRltdInf", E("MndtId", Reference(debit.MandateId, nameof(debit.MandateId))),
            E("DtOfSgntr", Date(debit.SignedOn)))),
        Agent("DbtrAgt"),
        E("Dbtr", E("Nm", Text(debit.DebtorName, 70, nameof(debit.DebtorName)))),
        Account("DbtrAcct", SpanishIban(debit.DebtorIban, nameof(debit.DebtorIban))),
        E("RmtInf", E("Ustrd", Text(debit.Concept, 140, nameof(debit.Concept)))));

    private static XElement Account(string tag, string iban) => E(tag, E("Id", E("IBAN", iban)));
    private static XElement Agent(string tag) => E(tag, E("FinInstnId", E("Othr", E("Id", "NOTPROVIDED"))));
    private static XElement E(string tag, params object[] contents) => new(Ns + tag, contents);
    private static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string SpanishIban(string value, string parameter)
    {
        var normalized = value.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        if (normalized.Length != 24 || !normalized.StartsWith("ES", StringComparison.Ordinal) ||
            !normalized[2..].All(char.IsAsciiDigit) || Mod97(normalized[4..] + normalized[..4]) != 1 ||
            normalized[12] != SpanishAccountCheckDigit(normalized.AsSpan(4, 8)) ||
            normalized[13] != SpanishAccountCheckDigit(normalized.AsSpan(14, 10)))
            throw new ArgumentException("Invalid Spanish SEPA IBAN.", parameter);
        return normalized;
    }

    private static char SpanishAccountCheckDigit(ReadOnlySpan<char> digits)
    {
        ReadOnlySpan<int> weights = [1, 2, 4, 8, 5, 10, 9, 7, 3, 6];
        var offset = weights.Length - digits.Length;
        var sum = 0;
        for (var index = 0; index < digits.Length; index++)
            sum += (digits[index] - '0') * weights[index + offset];

        return (11 - sum % 11) switch
        {
            11 => '0',
            10 => '1',
            var digit => (char)('0' + digit),
        };
    }

    private static string Identifier(string value, string parameter)
    {
        if (value.Length != 16 || !value.StartsWith("ES", StringComparison.Ordinal) ||
            !value[2..7].All(char.IsAsciiDigit) || !value[7..].All(IsUpperAsciiAlphanumeric) ||
            Mod97(value[7..] + value[..4]) != 1)
            throw new ArgumentException("Invalid Spanish SEPA party identifier.", parameter);
        return value;
    }

    private static int Mod97(string asciiAlphanumeric)
    {
        var remainder = 0;
        foreach (var character in asciiAlphanumeric)
            remainder = char.IsAsciiDigit(character)
                ? (remainder * 10 + character - '0') % 97
                : (remainder * 100 + character - 'A' + 10) % 97;
        return remainder;
    }

    private static string Reference(string value, string parameter, int maximumLength = 35)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximumLength ||
            !value.All(IsSepaCharacter) || value.StartsWith('/') || value.EndsWith('/') ||
            value.Contains("//", StringComparison.Ordinal))
            throw new ArgumentException("Invalid SEPA reference.", parameter);
        return value;
    }

    private static string Text(string value, int maximumLength, string parameter)
    {
        var text = string.Concat(value.Normalize(NormalizationForm.FormD)
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)).Trim();
        if (text.Length == 0 || text.Length > maximumLength || !text.All(IsSepaCharacter))
            throw new ArgumentException("Invalid SEPA text.", parameter);
        return text;
    }

    private static bool IsUpperAsciiAlphanumeric(char character) =>
        char.IsAsciiLetterUpper(character) || char.IsAsciiDigit(character);

    private static bool IsSepaCharacter(char character) =>
        char.IsAsciiLetterOrDigit(character) || "/-?:().,'+ ".Contains(character);
}
