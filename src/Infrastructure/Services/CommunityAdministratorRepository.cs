using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Communities;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Services;

public sealed class CommunityAdministratorRepository(CommunityDbContext db) : BaseRepository<CommunityMembership>(db), ICommunityAdministratorRepository
{
    private IQueryable<Guid> GlobalActors => from assignment in Context.UserRoles
        join role in Context.Roles on assignment.RoleId equals role.Id
        where role.NormalizedName == "GLOBALADMINISTRATOR" select assignment.UserId;
    private IQueryable<CommunityAdministratorDetails> Rows(Guid community, Guid actor, PageQuery page, Guid? personId = null)
    {
        var rows = from member in Context.CommunityMemberships.IgnoreQueryFilters().AsNoTracking()
            join person in Context.People on new { member.CommunityId, Id = member.PersonId } equals new { person.CommunityId, person.Id }
            join user in Context.Users on member.UserId equals user.Id
            where member.CommunityId == community && GlobalActors.Contains(actor) && (!personId.HasValue || person.Id == personId.Value)
            select new { Person = person, Member = member, User = user };
        if (!string.IsNullOrWhiteSpace(page.Search)) rows = rows.Where(x => x.Person.Name.Contains(page.Search) || (x.User.Email != null && x.User.Email.Contains(page.Search)));
        var ordered = page.Descending ? rows.OrderByDescending(x => x.Person.Name) : rows.OrderBy(x => x.Person.Name);
        return ordered.ThenBy(x => x.Person.Id).Skip(page.Offset).Take(page.Limit)
            .Select(x => new CommunityAdministratorDetails(x.Person.Id, x.Person.Name, x.User.Email, x.Member.IsEnabled, x.Member.IsAdministrator, x.Member.Version));
    }
    public async Task<IReadOnlyList<CommunityAdministratorDetails>> ListAsync(Guid community, Guid actor, PageQuery page, CancellationToken ct) =>
        await Rows(community, actor, page).ToListAsync(ct);
    public Task<CommunityAdministratorDetails?> GetAsync(Guid community, Guid person, Guid actor, CancellationToken ct) =>
        Rows(community, actor, new(1, 1), person).SingleOrDefaultAsync(ct);
    public async Task<WriteStatus> ChangeAsync(Guid community, Guid person, Guid actor, CommunityAdministratorChange input, DateTimeOffset at, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await CommunityUserRepository.LockAsync(Context, community, ct);
        if (!await GlobalActors.ContainsAsync(actor, ct)) return WriteStatus.NotFound;
        var target = await Context.CommunityMemberships.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(x => x.CommunityId == community && x.PersonId == person, ct);
        if (target is null) return WriteStatus.NotFound;
        if (target.Version != input.Version || (input.Administrator && !target.IsEnabled)) return WriteStatus.Conflict;
        if (input.Administrator && !await Context.People.AnyAsync(p => p.CommunityId == community && p.Id == person && !p.IsArchived, ct)) return WriteStatus.Conflict;
        if (target.IsAdministrator == input.Administrator) return WriteStatus.Updated;
        if (target.IsEnabled && target.IsAdministrator && !input.Administrator &&
            await Context.CommunityMemberships.CountAsync(x => x.CommunityId == community && x.IsAdministrator, ct) <= 1) return WriteStatus.Conflict;
        var changed = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "CommunityMemberships" SET "IsAdministrator"={input.Administrator}, "Version"="Version"+1
            WHERE "CommunityId"={community} AND "PersonId"={person} AND "Version"={input.Version}
            AND EXISTS(SELECT 1 FROM "AspNetUserRoles" ur JOIN "AspNetRoles" r ON ur."RoleId"=r."Id"
                WHERE ur."UserId"={actor} AND r."NormalizedName"='GLOBALADMINISTRATOR')
            """, ct);
        if (changed == 0) return WriteStatus.NotFound;
        Context.CommunityAccessAudits.Add(new(community, person, target.UserId, "Membership", target.Version + 1,
            "AccessChanged", actor, "Administrator", at, input.Reason, target.IsEnabled, input.Administrator));
        await Context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return WriteStatus.Updated;
    }
}
