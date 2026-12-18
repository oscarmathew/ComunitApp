using System.Globalization;
using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Banking;

namespace ComunitApp.Application.Collections;

public static class SepaConcept
{
    public static string? Build(DateOnly? due, string? reference, string property, bool partial)
    {
        if (due is null) return null;
        var unit = SpanishSepaData.NormalizeText(property, 140);
        if (unit is null) return null;
        var suffix = (partial ? " - Pagament parcial" : "") + " - " + unit;
        var prefix = reference is null
            ? "Quota " + due.Value.ToString("MMMM yyyy", CultureInfo.GetCultureInfo("ca-ES"))
            : "Derrama " + reference;
        var text = SpanishSepaData.NormalizeText(prefix, 220);
        var available = 140 - suffix.Length;
        if (text is null || available < 9) return null;
        return text[..Math.Min(text.Length, available)].TrimEnd() + suffix;
    }
}

/// <param name="HolderVersions">Holder version reviewed for each line, in the order of the batch detail.</param>
public sealed record GenerateSepaFile(int Version, bool MandatesVerified, string[]? Concepts, int[]? HolderVersions);
public interface ISepaFileRepository
{
    Task<Outcome<SepaBatchDetail>> GenerateAsync(Guid community, Guid actor, Guid batch, GenerateSepaFile input, CancellationToken ct);
    Task<Outcome<byte[]>> DownloadAsync(Guid community, Guid actor, Guid batch, CancellationToken ct);
}

public sealed class SepaFileService(ISepaFileRepository files, ICommunityAccessPolicy access, ICurrentAccount current)
    : BaseLogic(current)
{
    public async Task<Outcome<SepaBatchDetail>> GenerateAsync(Guid community, Guid batch, GenerateSepaFile input, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await access.CanAdministerAsync(community, ct))
            return Outcome<SepaBatchDetail>.Fail(Failure.NotFound);
        if (input.Version != 1 || !input.MandatesVerified || input.Concepts is not { Length: > 0 and <= SepaBatchService.MaxItems }
            || input.Concepts.Any(string.IsNullOrWhiteSpace) || input.HolderVersions?.Length != input.Concepts.Length
            || input.HolderVersions.Any(v => v < 1))
            return Outcome<SepaBatchDetail>.Fail(Failure.Invalid);
        return await files.GenerateAsync(community, actor, batch, input, ct);
    }

    public async Task<Outcome<byte[]>> DownloadAsync(Guid community, Guid batch, CancellationToken ct) =>
        CurrentUserId is Guid actor && await access.CanAdministerAsync(community, ct)
            ? await files.DownloadAsync(community, actor, batch, ct)
            : Outcome<byte[]>.Fail(Failure.NotFound);
}
