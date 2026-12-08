using System.IO.Compression;
using System.Security;
using System.Text;

namespace ComunitApp.Api.Tests;

internal static class XlsxFixture
{
    internal const string Namespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    internal static string Cell(string reference, string value, string? type = "inlineStr") => type == "inlineStr"
        ? $"<c r=\"{reference}\" t=\"inlineStr\"><is><t>{SecurityElement.Escape(value)}</t></is></c>"
        : $"<c r=\"{reference}\"{(type is null ? "" : $" t=\"{type}\"")}><v>{SecurityElement.Escape(value)}</v></c>";
    internal static string Row(int number, params string[] cells) => $"<row r=\"{number}\">{string.Concat(cells)}</row>";
    internal static string Header => Row(1, Cell("A1", "Date"), Cell("B1", "Description"), Cell("C1", "Amount"), Cell("D1", "Reference"), Cell("E1", "Currency"));
    internal static byte[] Create(string rows, string? secondRows = null, string? sharedStrings = null, bool date1904 = false,
        Action<Dictionary<string, string>>? change = null)
    {
        var entries = new Dictionary<string, string>
        {
            ["[Content_Types].xml"] = """
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                <Default Extension="xml" ContentType="application/xml"/>
                <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
                </Types>
                """,
            ["_rels/.rels"] = """
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="office" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>
                """,
            ["xl/workbook.xml"] = $"<workbook xmlns=\"{Namespace}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><workbookPr date1904=\"{(date1904 ? "1" : "0")}\"/><sheets><sheet name=\"Extracte fictici\" sheetId=\"1\" r:id=\"sheet1\"/>{(secondRows is null ? "" : "<sheet name=\"Segon full\" sheetId=\"2\" r:id=\"sheet2\"/>")}</sheets></workbook>",
            ["xl/_rels/workbook.xml.rels"] = $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"sheet1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>{(secondRows is null ? "" : "<Relationship Id=\"sheet2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet2.xml\"/>")}{(sharedStrings is null ? "" : "<Relationship Id=\"strings\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/sharedStrings\" Target=\"sharedStrings.xml\"/>")}</Relationships>",
            ["xl/worksheets/sheet1.xml"] = $"<worksheet xmlns=\"{Namespace}\"><sheetData>{rows}</sheetData></worksheet>",
        };
        if (secondRows is not null) entries["xl/worksheets/sheet2.xml"] = $"<worksheet xmlns=\"{Namespace}\"><sheetData>{secondRows}</sheetData></worksheet>";
        if (sharedStrings is not null) entries["xl/sharedStrings.xml"] = $"<sst xmlns=\"{Namespace}\">{sharedStrings}</sst>";
        change?.Invoke(entries);
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
            foreach (var (name, value) in entries)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
                writer.Write(value);
            }
        return buffer.ToArray();
    }
}
