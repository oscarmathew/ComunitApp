using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Banking;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed class CollectionRepository(CommunityDbContext db) : BaseRepository<StatementImportRow>(db), ICollectionRepository
{
    private Task<StatementImportRow?> FindAsync(StatementCredit credit, Guid actor, CancellationToken ct) =>
        ReadOnlyQuery.SingleOrDefaultAsync(r => r.CommunityId == credit.Community && r.BatchId == credit.Batch &&
            r.Id == credit.Row && Context.CanAdminister(credit.Community, actor), ct);

    private IQueryable<ReceiptCandidate> Matching(StatementCredit credit, Guid actor, decimal amount) =>
        Context.Database.SqlQuery<ReceiptCandidate>($"""
            SELECT r.id AS "Id", r.property AS "PropertyId", r.kind AS "Kind", r.version AS "Version",
                r.property_name AS "PropertyName", r.payer_name AS "PayerName", r.due_date AS "DueDate",
                r.amount::text AS "Amount", r.reference AS "Reference"
            FROM issued_receipts r JOIN "StatementBatches" b ON b."CommunityId"=r.community AND b."Id"={credit.Batch}
            WHERE r.community={credit.Community} AND comunitapp_can_administer({credit.Community},{actor})
                AND r.amount={amount} AND (r.account IS NULL OR r.account=b."AccountId")
            """);

    public async Task<Outcome<PageWindow<ReceiptCandidate>>> CandidatesAsync(StatementCredit credit, Guid actor,
        PageQuery page, CancellationToken ct)
    {
        var row = await FindAsync(credit, actor, ct);
        if (row is null) return Outcome<PageWindow<ReceiptCandidate>>.Fail(Failure.NotFound);
        if (row.PendingCredit() is not decimal amount)
            return Outcome<PageWindow<ReceiptCandidate>>.Fail(Failure.Conflict);
        var query = Matching(credit, actor, amount);
        if (page.Search?.Trim() is { Length: > 0 } search)
        {
            var term = search.ToLowerInvariant();
            query = query.Where(r => r.PropertyName.ToLower().Contains(term) || r.PayerName.ToLower().Contains(term) ||
                (r.Reference != null && r.Reference.ToLower().Contains(term)));
        }
        var rows = await query.OrderByDescending(r => r.DueDate).ThenBy(r => r.PropertyName)
            .ThenBy(r => r.Kind).ThenBy(r => r.PropertyId).ThenBy(r => r.Id)
            .Skip(page.Offset).Take(page.PageSize + 1).ToListAsync(ct);
        return Outcome<PageWindow<ReceiptCandidate>>.Success(PageWindow<ReceiptCandidate>.From(rows, page.Page, page.PageSize));
    }
}
