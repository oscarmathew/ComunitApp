using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;
using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Banking;
using ComunitApp.Infrastructure.Finance;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Collections;

public sealed class SepaFileRepository(CommunityDbContext db, TimeProvider clock, ISepaBatchRepository batches,
    SepaIbanProtection protection, ISepaFileGenerator generator) : ISepaFileRepository
{
    private sealed record Source(Guid Line, Guid Receipt, Guid Property, string Kind, Guid Mandate,
        DateOnly SignedOn, byte[] Envelope, decimal Amount);
    private sealed record Stored(byte[] ProtectedXml, byte[] Digest);
    private sealed record ReconstructedDebtor(Guid Line, string Name);

    private async Task<Outcome<SepaBatchDetail>> ReviewAsync(Guid community, Guid actor, Guid batch, CancellationToken ct)
    {
        await CommunityUserRepository.LockAsync(db, community, ct);
        await FinancialPersistence.LockAsync(db, community, ct);
        return await batches.ReadAsync(community, actor, batch, ct);
    }

    private async Task<DateTimeOffset> LocalNowAsync(Guid community, CancellationToken ct)
    {
        var zone = await db.Communities.Where(c => c.Id == community).Select(c => c.TimeZoneId).SingleAsync(ct);
        return TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(zone));
    }

    private static bool Valid(SepaBatchDetail detail, DateTimeOffset now) =>
        !detail.ProfileChanged && detail.CollectionDate >= DateOnly.FromDateTime(now.DateTime) &&
        detail.Items.Count > 0 && detail.Items.All(l => !l.Released && !l.Changed && l.Concept is not null &&
            l.DebtorName is not null && l.Issue is null);

    public async Task<Outcome<SepaBatchDetail>> GenerateAsync(Guid community, Guid actor, Guid batch,
        GenerateSepaFile input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var review = await ReviewAsync(community, actor, batch, ct);
        if (review.Value is not { } detail) return review;
        // The administrator confirmed these concepts and these holder versions; any change needs a new review.
        if (!input.MandatesVerified || input.Version != 1 || input.Concepts is null || input.HolderVersions is null ||
            !detail.Items.Select(l => l.Concept).SequenceEqual(input.Concepts) ||
            !detail.Items.Select(l => l.HolderVersion).SequenceEqual(input.HolderVersions.Select(v => (int?)v)))
            return Outcome<SepaBatchDetail>.Fail(Failure.Conflict);
        if (detail.State is "Generated" or "Downloaded") return review;
        var now = await LocalNowAsync(community, ct);
        if (detail.State != "Draft" || detail.Version != input.Version || !Valid(detail, now))
            return Outcome<SepaBatchDetail>.Fail(Failure.Conflict);

        var profile = await db.SepaCreditorProfiles.AsNoTracking().SingleAsync(p =>
            p.CommunityId == community && p.Version == detail.ProfileVersion, ct);
        var sources = await db.Database.SqlQuery<Source>($"""
            SELECT l.id AS "Line", coalesce(l.ordinary,l.assessment) AS "Receipt", l.property AS "Property",
                CASE WHEN l.ordinary IS NULL THEN 'Assessment' ELSE 'Ordinary' END AS "Kind",
                l.mandate AS "Mandate", m."SignedOn", m."ProtectedIban" AS "Envelope", l.amount AS "Amount"
            FROM sepa_batch_lines l JOIN "SepaMandates" m ON m."CommunityId"=l.community AND m."Id"=l.mandate
            WHERE l.community={community} AND l.batch={batch} AND l.released_at IS NULL
                AND m."CreditorIdentifier"={profile.CreditorIdentifier} AND m."RevokedAt" IS NULL
            ORDER BY l.id
            """).ToListAsync(ct);
        if (sources.Count != detail.ItemCount) return Outcome<SepaBatchDetail>.Fail(Failure.Conflict);
        var reviewed = detail.Items.ToDictionary(l => (l.Kind, l.Property, l.Id));
        var concepts = sources.Select(s => reviewed[(s.Kind, s.Property, s.Receipt)].Concept!).ToArray();
        var debtors = sources.Select(s => reviewed[(s.Kind, s.Property, s.Receipt)].DebtorName!).ToArray();
        var holders = sources.Select(s => reviewed[(s.Kind, s.Property, s.Receipt)].HolderVersion!.Value).ToArray();
        byte[] xml;
        try
        {
            var creditor = new SepaParty(profile.CreditorName, profile.CreditorIdentifier);
            var presenter = profile.PresenterIdentifier is null ? creditor :
                new SepaParty(profile.PresenterName!, profile.PresenterIdentifier);
            var debits = sources.Select((s, index) =>
            {
                var line = reviewed[(s.Kind, s.Property, s.Receipt)];
                return new SepaDebit(s.Line.ToString("N"), line.MandateReference, s.SignedOn,
                    SepaDebitSequence.Recurring, debtors[index], protection.Reveal(community, s.Mandate, s.Envelope),
                    s.Amount, concepts[index]);
            }).ToArray();
            xml = generator.Generate(new(batch.ToString("N")[..30], now, detail.CollectionDate, presenter, creditor,
                protection.RevealCreditorAccount(community, profile.BankAccountId, profile.ProtectedIban), debits));
        }
        catch (ArgumentException)
        {
            return Outcome<SepaBatchDetail>.Invalid("file", "sepa.file.invalid");
        }
        catch (CryptographicException) { return Outcome<SepaBatchDetail>.Fail(Failure.Conflict); }

        var digest = SHA256.HashData(xml);
        byte[] encrypted;
        try { encrypted = protection.ProtectFile(community, batch, xml); }
        finally { CryptographicOperations.ZeroMemory(xml); }
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO sepa_files (community,batch,format,protected_xml,sha256,verified_by,verified_at)
            VALUES ({community},{batch},{SepaCoreFileGenerator.XmlNamespace},{encrypted},{digest},{actor},{now.ToUniversalTime()})
            """, ct);
        var ids = sources.Select(s => s.Line).ToArray();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO sepa_file_concepts (community,batch,line,concept)
            SELECT {community},{batch},line,concept FROM unnest({ids},{concepts}) AS x(line,concept)
            """, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO sepa_file_debtors (community,batch,line,mandate,holder_version,debtor_name)
            SELECT {community},{batch},x.line,l.mandate,x.holder,x.name
            FROM unnest({ids},{holders},{debtors}) AS x(line,holder,name)
            JOIN sepa_batch_lines l ON l.community={community} AND l.id=x.line
            """, ct);
        if (!await RecordAsync(community, actor, batch, detail.Version, "Generated", ct))
            return Outcome<SepaBatchDetail>.Fail(Failure.NotFound);
        var result = await batches.ReadAsync(community, actor, batch, ct);
        if (result.Error is null) await tx.CommitAsync(ct);
        return result;
    }

    public async Task<Outcome<byte[]>> DownloadAsync(Guid community, Guid actor, Guid batch, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var review = await ReviewAsync(community, actor, batch, ct);
        if (review.Value is not { } detail) return Outcome<byte[]>.Fail(Failure.NotFound);
        if (detail.State is not ("Generated" or "Downloaded") || !Valid(detail, await LocalNowAsync(community, ct)))
            return Outcome<byte[]>.Fail(Failure.Conflict);
        var file = await db.Database.SqlQuery<Stored>($"""
            SELECT protected_xml AS "ProtectedXml", sha256 AS "Digest" FROM sepa_files
            WHERE community={community} AND batch={batch}
            """).SingleAsync(ct);
        byte[] xml;
        try { xml = protection.OpenFile(community, batch, file.ProtectedXml); }
        catch (CryptographicException) { return Outcome<byte[]>.Fail(Failure.Conflict); }
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(xml), file.Digest))
            return Outcome<byte[]>.Fail(Failure.Conflict);
        // A timestamp backfill is an estimate. Check it against the immutable XML before releasing the file.
        var reconstructed = await db.Database.SqlQuery<ReconstructedDebtor>($"""
            SELECT d.line AS "Line", coalesce(h.name,l.payer_name) AS "Name"
            FROM sepa_file_debtors d
            JOIN sepa_batch_lines l ON l.community=d.community AND l.id=d.line
            LEFT JOIN sepa_mandate_holders h ON h.community=d.community AND h.mandate=d.mandate AND h.version=d.holder_version
            WHERE d.community={community} AND d.batch={batch} AND d.reconstructed
            """).ToListAsync(ct);
        if (reconstructed.Count > 0 && !MatchesDebtors(xml, reconstructed))
        {
            CryptographicOperations.ZeroMemory(xml);
            return Outcome<byte[]>.Fail(Failure.Conflict);
        }
        if (!await RecordAsync(community, actor, batch, detail.Version, "Downloaded", ct))
            return Outcome<byte[]>.Fail(Failure.NotFound);
        await tx.CommitAsync(ct);
        return Outcome<byte[]>.Success(xml);
    }

    private static bool MatchesDebtors(byte[] xml, IReadOnlyList<ReconstructedDebtor> expected)
    {
        try
        {
            using var stream = new MemoryStream(xml, writable: false);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
                { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var document = XDocument.Load(reader);
            XNamespace ns = SepaCoreFileGenerator.XmlNamespace;
            var orders = document.Descendants(ns + "DrctDbtTxInf").ToArray();
            return expected.All(debtor =>
            {
                var matches = orders.Where(o => (string?)o.Element(ns + "PmtId")?.Element(ns + "EndToEndId")
                    == debtor.Line.ToString("N")).ToArray();
                return matches.Length == 1 && (string?)matches[0].Element(ns + "Dbtr")?.Element(ns + "Nm")
                    == SpanishSepaData.NormalizeText(debtor.Name, SpanishSepaData.PartyNameLength);
            });
        }
        catch (XmlException) { return false; }
    }

    private async Task<bool> RecordAsync(Guid community, Guid actor, Guid batch, int version, string kind, CancellationToken ct) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO sepa_batch_events (community,batch,version,kind,actor)
            SELECT {community},{batch},{version + 1},{kind},{actor}
            WHERE comunitapp_can_administer({community},{actor})
            """, ct) == 1;
}
