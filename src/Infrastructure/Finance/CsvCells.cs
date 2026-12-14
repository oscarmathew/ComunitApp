using System.Text;

namespace ComunitApp.Infrastructure.Finance;

internal static class CsvCells
{
    internal static void Line(StringBuilder output, IEnumerable<string> cells) => output.AppendJoin(';', cells.Select(cell => "\"" + cell.Replace("\"", "\"\"") + "\"")).Append("\r\n");
    internal static string SafeText(string value)
    {
        // Quoting alone does not stop spreadsheet formula interpretation.
        var start = value.AsSpan().TrimStart();
        while (start.Length > 0 && start[0] == '\uFEFF') start = start[1..].TrimStart();
        return start.Length > 0 && start[0] is '=' or '+' or '-' or '@' ? "'" + value : value;
    }
}
