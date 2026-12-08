using ComunitApp.Application.Common;
using ComunitApp.Application.Governance;
using ComunitApp.Domain.Governance;
using Microsoft.EntityFrameworkCore;
namespace ComunitApp.Infrastructure.Services;

public sealed class BoardRepository(CommunityDbContext db) : BaseRepository<BoardRevision>(db), IBoardRepository
{
    private IQueryable<BoardRevision> Allowed(Guid community, Guid actor) => ReadOnlyQuery.Where(x => x.CommunityId == community &&
        Context.CommunityMemberships.Any(m => m.CommunityId == community && m.UserId == actor && m.IsAdministrator));
    private Task<string?> Zone(Guid community, Guid actor, CancellationToken ct) => Context.Communities.Where(c => c.Id == community &&
        Context.CommunityMemberships.Any(m => m.CommunityId == community && m.UserId == actor && m.IsAdministrator)).Select(c => c.TimeZoneId).SingleOrDefaultAsync(ct);
    private async Task<BoardDetails> Details(BoardRevision revision, CancellationToken ct)
    {
        var seats = await (from seat in Context.BoardSeats.AsNoTracking()
            from person in Context.People.Where(p => p.CommunityId == seat.CommunityId && p.Id == seat.PersonId).DefaultIfEmpty()
            where seat.CommunityId == revision.CommunityId && seat.RevisionId == revision.Id
            orderby seat.IsPresident descending, seat.Name, seat.RoleId
            select new BoardSeatDetails(seat.RoleId, seat.Name, seat.IsPresident, seat.PersonId, person == null ? null : person.Name)).ToListAsync(ct);
        return new(revision.Id, revision.Version, revision.Confirmed, revision.EffectiveOn, revision.At, revision.Reason, revision.ActorUserId, seats);
    }
    public async Task<BoardState?> GetAsync(Guid community, Guid actor, DateTimeOffset at, CancellationToken ct)
    {
        var zone = await Zone(community, actor, ct); if (zone is null) return null;
        var latest = await Allowed(community, actor).OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);
        var current = latest is null ? null : latest.Confirmed ? latest : await Allowed(community, actor).Where(x => x.Confirmed && x.Version <= latest.Version).OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);
        return new(latest?.Version ?? 0, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime),
            current is null ? null : await Details(current, ct), latest is null || latest.Confirmed ? null : await Details(latest, ct));
    }
    public async Task<BoardDetails?> RevisionAsync(Guid community, Guid revision, Guid actor, CancellationToken ct)
    {
        var row = await Allowed(community, actor).SingleOrDefaultAsync(x => x.Id == revision, ct);
        return row is null ? null : await Details(row, ct);
    }
    public async Task<IReadOnlyList<BoardHistory>> HistoryAsync(Guid community, Guid actor, PageQuery page, CancellationToken ct) =>
        await Allowed(community, actor).OrderByDescending(x => x.Version).Skip(page.Offset).Take(page.Limit)
        .Select(x => new BoardHistory(x.Id, x.Version, x.Confirmed, x.EffectiveOn, x.At, x.Reason)).ToListAsync(ct);
    public async Task<WriteStatus> AppendAsync(BoardRevision revision, long expectedVersion, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await CommunityUserRepository.LockAsync(Context, revision.CommunityId, ct);
        var state = await GetAsync(revision.CommunityId, revision.ActorUserId, revision.At, ct);
        if (state is null) return WriteStatus.NotFound;
        if (state.Version != expectedVersion || revision.Version != expectedVersion + 1 ||
            (revision.Confirmed && (revision.EffectiveOn > state.Today || (state.Current is not null && revision.EffectiveOn < state.Current.EffectiveOn)))) return WriteStatus.Conflict;
        var ids = revision.Seats.Where(x => x.PersonId.HasValue).Select(x => x.PersonId!.Value).Distinct().ToArray();
        if (await Context.People.CountAsync(p => p.CommunityId == revision.CommunityId && ids.Contains(p.Id), ct) != ids.Length) return WriteStatus.NotFound;
        var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "BoardRevisions" ("CommunityId","Id","Version","Confirmed","EffectiveOn","ActorUserId","At","Reason")
            SELECT {revision.CommunityId},{revision.Id},{revision.Version},{revision.Confirmed},{revision.EffectiveOn},{revision.ActorUserId},{revision.At},{revision.Reason}
            WHERE EXISTS(SELECT 1 FROM "CommunityMemberships" WHERE "CommunityId"={revision.CommunityId} AND "UserId"={revision.ActorUserId} AND "IsEnabled" AND "IsAdministrator")
            """, ct);
        if (inserted == 0) return WriteStatus.NotFound;
        Context.BoardSeats.AddRange(revision.Seats); await Context.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return WriteStatus.Updated;
    }
}
