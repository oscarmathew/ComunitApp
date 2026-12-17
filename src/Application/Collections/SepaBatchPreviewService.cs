using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Banking;

namespace ComunitApp.Application.Collections;

public sealed record SepaBatchQuery(string CreditorIdentifier, DateOnly From, DateOnly To, DateOnly CollectionDate);
public sealed record SepaBatchRow(Guid Id, Guid Property, string Kind, string PropertyName, string PayerName,
    DateOnly DueDate, string Amount, string? MandateReference, string? MaskedIban, string? Blocker,
    Guid? ReturnId = null, string? ReturnReason = null, string? IssuedAmount = null, int Version = 1, Guid? MandateId = null,
    Guid? ReservedBatch = null);
public sealed record SepaBatchPreview(IReadOnlyList<SepaBatchRow> Items, int ReadyCount, int BlockedCount, string Total,
    int? ProfileVersion = null);

public interface ISepaBatchPreviewRepository
{
    Task<Outcome<SepaBatchPreview>> ReadAsync(Guid community, Guid actor, SepaBatchQuery query, CancellationToken ct);
}

public sealed class SepaBatchPreviewService(
    ISepaBatchPreviewRepository repository, ICommunityAccessPolicy access, ICurrentAccount current) : BaseLogic(current)
{
    public async Task<Outcome<SepaBatchPreview>> ReadAsync(Guid community, SepaBatchQuery query, CancellationToken ct)
    {
        if (CurrentUserId is not Guid actor || !await access.CanAdministerAsync(community, ct))
            return Outcome<SepaBatchPreview>.Fail(Failure.NotFound);
        if (!SpanishSepaData.IsPartyIdentifier(query.CreditorIdentifier))
            return Outcome<SepaBatchPreview>.Invalid("creditorIdentifier", "sepa.creditorIdentifier.invalid");
        if (query.From == default || query.From > query.To || query.To > query.CollectionDate)
            return Outcome<SepaBatchPreview>.Invalid("dates", "sepa.batch.dates.invalid");

        return await repository.ReadAsync(community, actor, query, ct);
    }
}
