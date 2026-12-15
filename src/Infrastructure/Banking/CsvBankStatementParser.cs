using System.Security.Cryptography;
using System.Text;
using ComunitApp.Application.Banking;

namespace ComunitApp.Infrastructure.Banking;

public sealed class CsvBankStatementParser : IBankStatementParser
{
    public const int MaximumBytes = 2 * 1024 * 1024;
    public const int MaximumRows = 10_000;
    public const int MaximumColumns = ComunitApp.Domain.Banking.CsvStatementLayout.MaximumColumns;
    public const int MaximumFieldLength = 4000;

    public async Task<StatementPreview> ParseAsync(Stream stream, StatementMapping mapping, int amountScale, CancellationToken cancellationToken)
    {
        ValidateMapping(mapping, amountScale);
        var (text, hash) = await ReadTextAsync(stream, cancellationToken);
        var records = ReadRecords(text, mapping.Delimiter, cancellationToken);
        return StatementRowNormalizer.Normalize(records, mapping, amountScale, hash, false, cancellationToken);
    }

    public async Task<StatementSample> SampleAsync(Stream stream, CancellationToken cancellationToken)
    {
        var (text, _) = await ReadTextAsync(stream, cancellationToken);
        (char Delimiter, List<StatementRecord> Records, int Score)? best = null;
        foreach (var delimiter in new[] { ';', ',', '\t' })
        {
            List<StatementRecord> records;
            try { records = ReadRecords(text, delimiter, cancellationToken); }
            catch (StatementParseException) { continue; }
            var counts = records.Take(StatementLayoutSuggester.SampleRows).GroupBy(record => record.Fields.Length)
                .Where(group => group.Key >= 3).OrderByDescending(group => group.Count()).FirstOrDefault();
            var score = counts is null ? 0 : counts.Count() * counts.Key;
            if (score > 0 && (best is null || score > best.Value.Score)) best = (delimiter, records, score);
        }
        if (best is null) throw new StatementParseException("statement.suggest.unreadable");
        return new StatementSample(best.Value.Delimiter, best.Value.Records.Take(StatementLayoutSuggester.SampleRows)
            .Select(record => (IReadOnlyList<string>)record.Fields).ToArray());
    }

    private static async Task<(string Text, string Hash)> ReadTextAsync(Stream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[8192];
        using var content = new MemoryStream();
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (content.Length + read > MaximumBytes) throw new StatementParseException("statement.file.tooLarge");
            await content.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        if (content.Length == 0) throw new StatementParseException("statement.file.empty");
        string text;
        try { text = await Decode(content, new UTF8Encoding(false, true), true, cancellationToken); }
        catch (DecoderFallbackException)
        {
            // Spanish bank exports are often Windows-1252. Undefined bytes still fail instead of being replaced.
            var legacy = CodePagesEncodingProvider.Instance.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)!;
            try { text = await Decode(content, legacy, false, cancellationToken); }
            catch (DecoderFallbackException) { throw new StatementParseException("statement.encoding.invalid"); }
            // .NET maps the five undefined bytes (0x81, 0x8D, 0x8F, 0x90, 0x9D) to C1 controls, which signal binary data.
            if (text.Any(c => c is >= '\u0080' and <= '\u009f')) throw new StatementParseException("statement.encoding.invalid");
        }
        if (text.Contains('\0')) throw new StatementParseException("statement.encoding.invalid");
        return (text, Convert.ToHexString(SHA256.HashData(content.GetBuffer().AsSpan(0, (int)content.Length))));
    }

    private static async Task<string> Decode(MemoryStream content, Encoding encoding, bool detectBom, CancellationToken cancellationToken)
    {
        content.Position = 0;
        using var reader = new StreamReader(content, encoding, detectBom, leaveOpen: true);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    private static void ValidateMapping(StatementMapping mapping, int scale)
    {
        if (scale is < 0 or > 6 || !mapping.IsValid())
            throw new StatementParseException("statement.mapping.invalid");
    }

    internal static List<StatementRecord> ReadRecords(string text, char delimiter, CancellationToken cancellationToken)
    {
        var records = new List<StatementRecord>(); var recordNumber = 0; var fields = new List<string>(); var field = new StringBuilder();
        var quoted = false; var closedQuote = false; var started = false;
        void FinishField()
        {
            fields.Add(field.ToString()); field.Clear(); closedQuote = false; started = false;
            if (fields.Count > MaximumColumns) throw new StatementParseException("statement.columns.tooMany");
        }
        void FinishRecord()
        {
            FinishField();
            recordNumber++;
            if (fields.Any(value => value.Length > 0)) records.Add(new(recordNumber, fields.ToArray()));
            fields.Clear();
            if (records.Count > MaximumRows + 1) throw new StatementParseException("statement.rows.tooMany");
        }
        for (var index = 0; index < text.Length; index++)
        {
            if (index % 8192 == 0) cancellationToken.ThrowIfCancellationRequested();
            var character = text[index];
            if (quoted)
            {
                if (character == '"')
                {
                    if (index + 1 < text.Length && text[index + 1] == '"') { field.Append('"'); index++; }
                    else { quoted = false; closedQuote = true; }
                }
                else field.Append(character);
            }
            else if (character == delimiter) FinishField();
            else if (character is '\r' or '\n')
            {
                if (character == '\r' && index + 1 < text.Length && text[index + 1] == '\n') index++;
                FinishRecord();
            }
            else if (closedQuote) throw new StatementParseException("statement.csv.invalid");
            else if (character == '"')
            {
                if (started) throw new StatementParseException("statement.csv.invalid");
                quoted = true; started = true;
            }
            else { started = true; field.Append(character); }
            if (field.Length > MaximumFieldLength) throw new StatementParseException("statement.field.tooLong");
        }
        if (quoted) throw new StatementParseException("statement.csv.invalid");
        if (started || closedQuote || fields.Count > 0 || field.Length > 0) FinishRecord();
        return records;
    }
}
