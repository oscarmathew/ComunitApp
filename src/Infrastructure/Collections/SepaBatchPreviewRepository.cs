using System.Data;
using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Expenses;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Collections;

public sealed class SepaBatchPreviewRepository(CommunityDbContext db, TimeProvider clock) : ISepaBatchPreviewRepository
{
    public async Task<Outcome<SepaBatchPreview>> ReadAsync(
        Guid community, Guid actor, SepaBatchQuery query, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var read = await SepaBatchCandidates.ReadAsync(db, clock, community, actor, query, ct);
        if (read.Value is not { } candidates) return new(null, read.Error, read.ValidationErrors);

        // The version lets a later save detect a profile change; a manual creditor has none.
        var profileVersion = await db.SepaCreditorProfiles.AsNoTracking().Where(p => p.CommunityId == community)
            .OrderByDescending(p => p.Version).Select(p => new { p.Version, p.CreditorIdentifier })
            .FirstOrDefaultAsync(ct) is { } profile && profile.CreditorIdentifier == query.CreditorIdentifier
            ? profile.Version : (int?)null;
        await tx.CommitAsync(ct);

        var rows = candidates.Select(r => new SepaBatchRow(r.Id, r.Property, r.Kind, r.PropertyName, r.PayerName,
            r.DueDate, EuroMoney.Text(r.Amount), r.MandateCount == 1 ? r.MandateReference : null,
            r.MandateCount == 1 ? "•••• " + r.IbanEnding : null, r.Blocker,
            r.ReturnId, r.ReturnReason,
            r.Amount < r.IssuedAmount ? EuroMoney.Text(r.IssuedAmount) : null,
            r.Version, r.MandateCount == 1 ? r.MandateId : null, r.ReservedBatch)).ToArray();

        var ready = candidates.Where(r => r.Blocker is null).ToArray();
        return Outcome<SepaBatchPreview>.Success(new(rows, ready.Length, rows.Length - ready.Length,
            EuroMoney.Total(ready.Select(r => r.Amount)), profileVersion));
    }
}