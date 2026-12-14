using System.Text;
using ComunitApp.Application.Banking;
using ComunitApp.Application.Expenses;
using ComunitApp.Infrastructure.Banking;

namespace ComunitApp.Infrastructure.Services;

public sealed class CategoryFileReader : ICategoryFileReader
{
    public async Task<IReadOnlyList<CategoryCopy>?> ReadAsync(Stream file, string extension, CancellationToken ct)
    {
        try
        {
            List<StatementRecord> records;
            if (extension == ".xlsx") records = await XlsxBankStatementParser.ReadTextColumnsAsync(file, ct);
            else if (extension == ".csv")
            {
                using var reader = new StreamReader(file, new UTF8Encoding(false, true), leaveOpen: true);
                var text = await reader.ReadToEndAsync(ct);
                var header = new StringReader(text).ReadLine();
                records = CsvBankStatementParser.ReadRecords(text, header?.Contains(';') == true ? ';' : ',', ct);
            }
            else return null;
            if (records.Count is < 2 or > 201 || records.Any(r => r.Errors?.Count > 0 ||
                r.Fields.Skip(2).Any(f => !string.IsNullOrWhiteSpace(f)) || r.Fields.Any(f => f.Contains('\0')))) return null;
            var columns = records[0].Fields;
            if (columns[0].Trim().ToLowerInvariant() is not ("nom" or "nombre" or "name") ||
                columns.ElementAtOrDefault(1)?.Trim().ToLowerInvariant() is not (null or "" or "descripció" or "descripcio" or "descripción" or "description"))
                return null;
            return records.Skip(1).Select(r => new CategoryCopy(r.Fields[0].Trim(),
                Description: r.Fields.ElementAtOrDefault(1)?.Trim())).ToArray();
        }
        catch (Exception error) when (error is StatementParseException or DecoderFallbackException)
        {
            return null;
        }
    }
}
