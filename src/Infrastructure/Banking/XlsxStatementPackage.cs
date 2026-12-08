using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;
using ComunitApp.Application.Banking;

namespace ComunitApp.Infrastructure.Banking;

// Read-only OOXML subset; never extracts files or resolves external resources.
internal sealed class XlsxStatementPackage : IDisposable
{
    private const int MaximumEntries = 256;
    private const long MaximumExpandedBytes = 32 * 1024 * 1024;
    private const long MaximumPartBytes = 16 * 1024 * 1024;
    private readonly MemoryStream content;
    private readonly ZipArchive archive;
    private readonly Dictionary<string, ZipArchiveEntry> entries = new(StringComparer.Ordinal);
    private long expandedRead;
    internal string Hash { get; }
    internal static readonly XNamespace Relationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    private XlsxStatementPackage(byte[] bytes)
    {
        content = new(bytes, false);
        archive = new(content, ZipArchiveMode.Read);
        Hash = Convert.ToHexString(SHA256.HashData(bytes));
        if (archive.Entries.Count == 0) throw Invalid();
        if (archive.Entries.Count > MaximumEntries) throw new StatementParseException("statement.xlsx.limits");
        long expanded = 0;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName;
            if (name.EndsWith('/')) continue;
            if (!ValidPath(name) || !names.Add(name) || entry.Length > MaximumPartBytes || (expanded += entry.Length) > MaximumExpandedBytes)
                throw new StatementParseException("statement.xlsx.limits");
            if (name.Contains("vbaProject", StringComparison.OrdinalIgnoreCase) || name.StartsWith("xl/activeX/", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("xl/embeddings/", StringComparison.OrdinalIgnoreCase) || name.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase))
                throw new StatementParseException("statement.xlsx.unsupported");
            entries.Add(name, entry);
        }
    }
    internal static async Task<XlsxStatementPackage> OpenAsync(Stream source, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192]; int read;
        while ((read = await source.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > CsvBankStatementParser.MaximumBytes) throw new StatementParseException("statement.file.tooLarge");
            await buffer.WriteAsync(chunk.AsMemory(0, read), ct);
        }
        if (buffer.Length == 0) throw new StatementParseException("statement.file.empty");
        return new(buffer.ToArray());
    }
    internal IEnumerable<string> RelationshipParts => entries.Keys.Where(name => name.EndsWith(".rels", StringComparison.Ordinal));
    internal XmlReader Reader(string path, long maximumCharacters = MaximumPartBytes)
    {
        if (!entries.TryGetValue(path, out var entry)) throw Invalid();
        return XmlReader.Create(new BoundedPartStream(entry.Open(), this), new XmlReaderSettings
        {
            Async = true,
            CloseInput = true,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = maximumCharacters,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
        });
    }
    internal async Task<XDocument> MetadataAsync(string path, CancellationToken ct)
    {
        using var reader = Reader(path, 256 * 1024);
        return await XDocument.LoadAsync(reader, LoadOptions.None, ct);
    }
    internal async Task<IReadOnlyList<PackageRelationship>> ReadRelationshipsAsync(string path, CancellationToken ct)
    {
        var document = await MetadataAsync(path, ct);
        if (document.Root?.Name != Relationships + "Relationships") throw Invalid();
        var result = new List<PackageRelationship>(); var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in document.Root.Elements(Relationships + "Relationship"))
        {
            var id = (string?)item.Attribute("Id"); var type = (string?)item.Attribute("Type"); var target = (string?)item.Attribute("Target");
            if (string.IsNullOrWhiteSpace(id) || id.Length > 100 || !ids.Add(id) || string.IsNullOrWhiteSpace(type) || string.IsNullOrWhiteSpace(target)) throw Invalid();
            if ((string?)item.Attribute("TargetMode") is not (null or "Internal")) throw new StatementParseException("statement.xlsx.unsupported");
            result.Add(new(id, type, target));
        }
        return result;
    }
    internal static string Resolve(string sourcePart, string target)
    {
        if (target.Contains('\\') || target.Contains(':') || target.Contains('%') || target.Contains('?') || target.Contains('#')) throw Invalid();
        var parts = new List<string>();
        if (!target.StartsWith('/') && sourcePart.Contains('/')) parts.AddRange(sourcePart[..(sourcePart.LastIndexOf('/') + 1)].Split('/', StringSplitOptions.RemoveEmptyEntries));
        foreach (var part in target.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".") continue;
            if (part == "..") { if (parts.Count == 0) throw Invalid(); parts.RemoveAt(parts.Count - 1); }
            else parts.Add(part);
        }
        var path = string.Join('/', parts);
        if (!ValidPath(path)) throw Invalid();
        return path;
    }
    internal static string RelationshipsFor(string part)
    {
        var slash = part.LastIndexOf('/');
        return slash < 0 ? "_rels/" + part + ".rels" : part[..(slash + 1)] + "_rels/" + part[(slash + 1)..] + ".rels";
    }
    internal static bool RelationshipType(string type, string suffix) => type == "http://schemas.openxmlformats.org/officeDocument/2006/relationships/" + suffix || type == "http://purl.oclc.org/ooxml/officeDocument/relationships/" + suffix;
    internal static bool SpreadsheetNamespace(XNamespace ns) => ns == "http://schemas.openxmlformats.org/spreadsheetml/2006/main" || ns == "http://purl.oclc.org/ooxml/spreadsheetml/main";
    private static bool ValidPath(string path) => path.Length is > 0 and <= 240 && !path.StartsWith('/') && !path.Contains('\\') && !path.Contains(':') &&
        path.Split('/').All(part => part.Length > 0 && part is not ("." or ".."));
    internal static StatementParseException Invalid() => new("statement.xlsx.invalid");
    private sealed class BoundedPartStream(Stream source, XlsxStatementPackage owner) : Stream
    {
        private long bytes;
        private int Count(int count)
        {
            bytes += count; owner.expandedRead += count;
            if (bytes > MaximumPartBytes || owner.expandedRead > MaximumExpandedBytes)
                throw new StatementParseException("statement.xlsx.limits");
            return count;
        }
        public override int Read(byte[] buffer, int offset, int count) => Count(source.Read(buffer, offset, count));
        public override int Read(Span<byte> buffer) => Count(source.Read(buffer));
        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => Count(await source.ReadAsync(buffer.AsMemory(offset, count), ct));
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => Count(await source.ReadAsync(buffer, ct));
        protected override void Dispose(bool disposing) { if (disposing) source.Dispose(); base.Dispose(disposing); }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
    public void Dispose() { archive.Dispose(); content.Dispose(); }
}
internal sealed record PackageRelationship(string Id, string Type, string Target);
