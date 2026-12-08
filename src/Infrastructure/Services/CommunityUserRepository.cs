using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Services;

public sealed class CommunityUserRepository(CommunityDbContext db) : BaseRepository<Person>(db), ICommunityUserRepository
{
    internal static Task<int> LockAsync(CommunityDbContext db, Guid community, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({"community-access:" + community}))", ct);
    private IQueryable<CommunityMembership> All => Context.CommunityMemberships.IgnoreQueryFilters().AsNoTracking();
    private Task<bool> Allowed(Guid community, Guid actor, CancellationToken ct) => All.AnyAsync(a =>
        a.CommunityId == community && a.UserId == actor && a.IsEnabled && a.IsAdministrator, ct);
    private IQueryable<CommunityUserDetails> Rows(Guid community, Guid actor, string? search, bool descending, int skip, int take, Guid? person = null)
    {
        var people = ReadOnlyQuery.Where(p => p.CommunityId == community && (!person.HasValue || p.Id == person.Value) &&
            Context.CommunityMemberships.IgnoreQueryFilters().Any(a => a.CommunityId == community && a.UserId == actor && a.IsEnabled && a.IsAdministrator));
        var query = from p in people
                    from m in Context.CommunityMemberships.IgnoreQueryFilters().Where(m => m.CommunityId == community && m.PersonId == p.Id).DefaultIfEmpty()
                    from u in Context.Users.Where(u => m != null && u.Id == m.UserId).DefaultIfEmpty()
                    from i in Context.CommunityInvitations.Where(i => i.CommunityId == community && i.PersonId == p.Id && i.AcceptedAt == null && i.RevokedAt == null)
                        .OrderByDescending(i => i.ExpiresAt).ThenBy(i => i.Id).Take(1).DefaultIfEmpty()
                    where string.IsNullOrWhiteSpace(search) || p.Name.Contains(search) || (u != null && u.Email != null && u.Email.Contains(search))
                    select new { Person = p, Membership = m, Login = u == null ? null : u.Email, Invitation = i };
        var ordered = descending ? query.OrderByDescending(row => row.Person.Name) : query.OrderBy(row => row.Person.Name);
        return ordered.ThenBy(row => row.Person.Id).Skip(skip).Take(take).Select(row => new CommunityUserDetails(
            row.Person.Id, row.Person.Name, row.Person.Email, row.Membership == null ? null : row.Membership.UserId, row.Login,
            row.Membership != null && row.Membership.IsEnabled, row.Membership != null && row.Membership.IsAdministrator,
            row.Membership == null ? 0 : row.Membership.Version, row.Invitation == null ? null : row.Invitation.Id,
            row.Invitation == null ? null : row.Invitation.ExpiresAt, row.Invitation == null ? null : row.Invitation.Version,
            row.Invitation == null ? null : row.Invitation.Email, row.Membership != null && row.Membership.UserId == actor));
    }
    public async Task<IReadOnlyList<CommunityUserDetails>> ListAsync(Guid community, Guid actor, PageQuery page, CancellationToken ct) =>
        await Rows(community, actor, page.Search, page.Descending, page.Offset, page.Limit).ToListAsync(ct);
    public Task<CommunityUserDetails?> GetAsync(Guid community, Guid person, Guid actor, CancellationToken ct) =>
        Rows(community, actor, null, false, 0, 1, person).SingleOrDefaultAsync(ct);
    public async Task<WriteStatus> ChangeAsync(Guid community, Guid person, Guid actor, CommunityUserChange input, DateTimeOffset at, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct); await LockAsync(Context, community, ct);
        if (!await Allowed(community, actor, ct)) return WriteStatus.NotFound;
        var target = await All.SingleOrDefaultAsync(m => m.CommunityId == community && m.PersonId == person, ct);
        if (target is null) return WriteStatus.NotFound;
        if (target.IsAdministrator || target.UserId == actor || target.Version != input.Version || input.Administrator.HasValue) return WriteStatus.Conflict;
        var administrator = target.IsAdministrator;
        if (target.IsEnabled && administrator && !input.Enabled && await All.CountAsync(m => m.CommunityId == community && m.IsEnabled && m.IsAdministrator, ct) <= 1) return WriteStatus.Conflict;
        if (target.IsEnabled == input.Enabled) return WriteStatus.Updated;
        var changed = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "CommunityMemberships" SET "IsEnabled"={input.Enabled}, "IsAdministrator"={administrator}, "Version"="Version"+1
            WHERE "CommunityId"={community} AND "UserId"={target.UserId} AND "PersonId"={person} AND "Version"={input.Version}
            AND EXISTS(SELECT 1 FROM "CommunityMemberships" actor WHERE actor."CommunityId"={community} AND actor."UserId"={actor} AND actor."IsEnabled" AND actor."IsAdministrator")
            """, ct);
        if (changed == 0) return WriteStatus.Conflict;
        Context.CommunityAccessAudits.Add(new(community, person, target.UserId, "Membership", target.Version + 1, "AccessChanged", actor, "Administrator", at, input.Reason, input.Enabled, administrator));
        await Context.SaveChangesAsync(ct); await tx.CommitAsync(ct); return WriteStatus.Updated;
    }
    public async Task<WriteStatus> RevokeInvitationAsync(Guid community, Guid person, Guid invitation, Guid actor, InvitationRevoke input, DateTimeOffset at, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct); await LockAsync(Context, community, ct);
        if (!await Allowed(community, actor, ct)) return WriteStatus.NotFound;
        var target = await Context.CommunityInvitations.AsNoTracking().SingleOrDefaultAsync(i => i.CommunityId == community && i.PersonId == person && i.Id == invitation, ct);
        if (target is null) return WriteStatus.NotFound;
        if (target.AcceptedAt.HasValue || target.RevokedAt.HasValue || target.Version != input.Version) return WriteStatus.Conflict;
        var changed = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "CommunityInvitations" SET "RevokedAt"={at}, "Version"="Version"+1
            WHERE "CommunityId"={community} AND "PersonId"={person} AND "Id"={invitation} AND "Version"={input.Version} AND "AcceptedAt" IS NULL AND "RevokedAt" IS NULL
            AND EXISTS(SELECT 1 FROM "CommunityMemberships" a WHERE a."CommunityId"={community} AND a."UserId"={actor} AND a."IsEnabled" AND a."IsAdministrator")
            """, ct);
        if (changed == 0) return WriteStatus.Conflict;
        Context.CommunityAccessAudits.Add(new(community, person, invitation, "Invitation", input.Version + 1, "InvitationRevoked", actor, "Administrator", at, input.Reason));
        await Context.SaveChangesAsync(ct); await tx.CommitAsync(ct); return WriteStatus.Updated;
    }
    public async Task<IReadOnlyList<CommunityAccessHistory>> HistoryAsync(Guid community, Guid person, Guid actor, PageQuery page, CancellationToken ct) =>
        await Context.CommunityAccessAudits.AsNoTracking().Where(item => item.CommunityId == community && item.PersonId == person &&
            Context.CommunityMemberships.IgnoreQueryFilters().Any(m => m.CommunityId == community && m.UserId == actor && m.IsEnabled && m.IsAdministrator))
        .OrderByDescending(item => item.At).ThenBy(item => item.Id).Skip(page.Offset).Take(page.Limit)
        .Select(item => new CommunityAccessHistory(item.Action, item.Source, item.Version, item.At, item.Reason, item.Enabled, item.IsAdministrator,
            item.ActorUserId, (from m in Context.CommunityMemberships.IgnoreQueryFilters()
                               join p in Context.People on new { m.CommunityId, Id = m.PersonId } equals new { p.CommunityId, p.Id }
                               where m.CommunityId == community && m.UserId == item.ActorUserId
                               select p.Name).SingleOrDefault())).ToListAsync(ct);
}
