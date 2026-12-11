using ComunitApp.Application.Assessments;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Assessments;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComunitApp.Infrastructure.Services;

public sealed class ReceiptRepository(CommunityDbContext db) : BaseRepository<Property>(db), IReceiptRepository
{
    private Task<bool> Allowed(Guid community, Guid property, Guid actor, CancellationToken ct) =>
        ReadOnlyQuery.AnyAsync(p => p.CommunityId == community && p.Id == property && Context.CanAdminister(community, actor), ct);

    public async Task<List<OwnershipPeriod>?> OptionsAsync(Guid community, Guid property, Guid actor, DateOnly due, CancellationToken ct)
    {
        if (!await Allowed(community, property, actor, ct)) return null;
        var first = new DateOnly(due.Year, due.Month, 1);
        var before = DateOnly.FromDayNumber(Math.Max(0, first.DayNumber - 1));
        var last = new DateOnly(due.Year, due.Month, DateTime.DaysInMonth(due.Year, due.Month));
        var periods = await (from o in Context.Ownerships.AsNoTracking()
            join p in Context.People on new { o.CommunityId, Id = o.PersonId } equals new { p.CommunityId, p.Id }
            where o.CommunityId == community && o.PropertyId == property && !o.IsSuperseded &&
                o.ValidFrom <= last && (o.ValidTo == null || o.ValidTo >= before) && Context.CanAdminister(community, actor)
            select new OwnershipPeriod(o.Id, o.PersonId, p.Name, o.ValidFrom, o.ValidTo)).ToListAsync(ct);
        return ReceiptPayers.Eligible(due, periods).ToList();
    }

    private IQueryable<ReceiptRow> Rows(Guid community, Guid property, Guid actor) => Context.Database.SqlQuery<ReceiptRow>($"""
        SELECT id AS "Id", reference AS "Reference", due_date AS "DueDate", amount::text AS "Amount",
            ownership AS "OwnershipId", payer_name AS "PayerName", version AS "Version", reason AS "Reason"
        FROM assessment_receipts WHERE community={community} AND property={property} AND comunitapp_can_administer({community},{actor})
        """);

    public async Task<List<ReceiptRow>?> ListAsync(Guid community, Guid property, Guid actor, CancellationToken ct) =>
        await Allowed(community, property, actor, ct) ? await Rows(community, property, actor)
            .OrderByDescending(r => r.DueDate).ThenBy(r => r.Id).ThenByDescending(r => r.Version).ToListAsync(ct) : null;

    public async Task<Outcome<ReceiptRow>> RecordAsync(Guid community, Guid property, Guid actor, Guid? receipt, ReceiptInput input, CancellationToken ct)
    {
        try
        {
            await using var tx = await Context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var options = await OptionsAsync(community, property, actor, input.DueDate, ct);
            if (options is null) return Outcome<ReceiptRow>.Fail(Failure.NotFound);
            var payer = options.SingleOrDefault(p => p.Id == input.OwnershipId);
            if (payer is null) return Outcome<ReceiptRow>.Fail(Failure.Conflict);
            EuroMoney.TryParse(input.Amount, out var amount);
            var id = receipt ?? Guid.NewGuid();
            var reference = input.Reference.Trim();
            var version = input.ExpectedVersion + 1;
            var reason = receipt.HasValue ? input.Reason!.Trim() : null;
            if (receipt.HasValue)
            {
                var old = await Rows(community, property, actor).Where(r => r.Id == id).OrderByDescending(r => r.Version).FirstOrDefaultAsync(ct);
                if (old is null) return Outcome<ReceiptRow>.Fail(Failure.NotFound);
                if (old.Version != input.ExpectedVersion || old.Reference != reference || old.DueDate != input.DueDate ||
                    old.Amount != EuroMoney.Text(amount) || old.OwnershipId == payer.Id) return Outcome<ReceiptRow>.Fail(Failure.Conflict);
            }
            var count = await Context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO assessment_receipts (community,property,id,version,reference,due_date,amount,ownership,payer_name,actor,reason)
                SELECT {community},{property},{id},{version},{reference},{input.DueDate},{amount},{payer.Id},{payer.Name},{actor},{reason}
                WHERE comunitapp_can_administer({community},{actor})
                """, ct);
            if (count != 1) return Outcome<ReceiptRow>.Fail(Failure.NotFound);
            await tx.CommitAsync(ct);
            return Outcome<ReceiptRow>.Success(new(id, reference, input.DueDate, EuroMoney.Text(amount), payer.Id, payer.Name, version, reason));
        }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.SerializationFailure)
        {
            return Outcome<ReceiptRow>.Fail(Failure.Conflict);
        }
    }
}
