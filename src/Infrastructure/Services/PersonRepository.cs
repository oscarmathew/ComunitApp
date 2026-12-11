using ComunitApp.Application.Common;
using ComunitApp.Application.People;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.People;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComunitApp.Infrastructure.Services;

public sealed class PersonRepository(CommunityDbContext db, TimeProvider? time = null) : BaseRepository<Person>(db), IPersonRepository
{
    private IQueryable<Person> Authorized(Guid communityId, Guid userId) =>
        Context.People.Where(person => person.CommunityId == communityId &&
            Context.CanAdminister(person.CommunityId, userId));

    public async Task<IReadOnlyList<PersonDetails>> ListAsAdministratorAsync(Guid communityId, Guid userId,
        PageQuery page, CancellationToken cancellationToken, bool includeArchived = false)
    {
        var query = Authorized(communityId, userId).AsNoTracking().Where(person => includeArchived || !person.IsArchived);
        var now = (time ?? TimeProvider.System).GetUtcNow();
        if (!string.IsNullOrWhiteSpace(page.Search))
        {
            var pattern = "%" + page.Search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            query = query.Where(person => EF.Functions.ILike(Context.Unaccent(person.Name), Context.Unaccent(pattern), "\\"));
        }
        var ordered = (page.SortBy, page.Descending) switch
        {
            ("email", false) => query.OrderBy(person => person.Email),
            ("email", true) => query.OrderByDescending(person => person.Email),
            (_, true) => query.OrderByDescending(person => person.Name),
            _ => query.OrderBy(person => person.Name),
        };
        return await ordered.ThenBy(person => person.Id)
            .Skip(page.Offset).Take(page.Limit)
            .Select(person => new PersonDetails(person.Id, person.Name, person.Email, person.Version, person.IsArchived,
                Context.CommunityMemberships.IgnoreQueryFilters()
                    .Where(member => member.CommunityId == communityId && member.PersonId == person.Id)
                    .Select(member => member.IsEnabled ? "active" : "disabled").FirstOrDefault() ??
                (Context.CommunityInvitations.Any(invitation => invitation.CommunityId == communityId &&
                    invitation.PersonId == person.Id && invitation.AcceptedAt == null && invitation.RevokedAt == null && invitation.ExpiresAt > now &&
                    !person.IsArchived && Context.CanAdminister(communityId, invitation.IssuedByUserId))
                    ? "invited" : "none")))
            .ToListAsync(cancellationToken);
    }

    public Task<PersonDetails?> GetAsAdministratorAsync(Guid communityId, Guid personId, Guid userId,
        CancellationToken cancellationToken) =>
        Authorized(communityId, userId).AsNoTracking().Where(person => person.Id == personId)
            .Select(person => new PersonDetails(person.Id, person.Name, person.Email, person.Version, person.IsArchived))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<PersonWriteStatus> AddAsAdministratorAsync(Person person, Guid userId, CancellationToken cancellationToken)
    {
        try
        {
            var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "People" ("CommunityId", "Id", "Name", "Email", "Version")
                SELECT {person.CommunityId}, {person.Id}, {person.Name}, {person.Email}, {person.Version}
                WHERE comunitapp_can_administer({person.CommunityId}, {userId})
                """, cancellationToken);
            return inserted == 0 ? PersonWriteStatus.NotFound : PersonWriteStatus.Updated;
        }
        catch (PostgresException exception) when (IsDuplicateName(exception))
        {
            return PersonWriteStatus.DuplicateName;
        }
    }

    public async Task<PersonWriteStatus> UpdateAsAdministratorAsync(Guid communityId, Guid personId, Guid userId,
        PersonInput input, CancellationToken cancellationToken)
    {
        var validated = new Person(communityId, personId, input.Name, input.Email);
        if (input.Version < 1 || input.Version == long.MaxValue) throw new DomainRuleException("version.invalid");
        var query = Authorized(communityId, userId).Where(person => person.Id == personId);
        try
        {
            var changed = await query.Where(person => person.Version == input.Version).ExecuteUpdateAsync(update =>
                update.SetProperty(person => person.Name, validated.Name)
                    .SetProperty(person => person.Email, validated.Email)
                    .SetProperty(person => person.Version, person => person.Version + 1), cancellationToken);
            if (changed != 0) return PersonWriteStatus.Updated;
            return await query.AnyAsync(cancellationToken) ? PersonWriteStatus.Conflict : PersonWriteStatus.NotFound;
        }
        catch (PostgresException exception) when (IsDuplicateName(exception))
        {
            return PersonWriteStatus.DuplicateName;
        }
    }

    private static bool IsDuplicateName(PostgresException exception) =>
        exception.SqlState == PostgresErrorCodes.UniqueViolation && exception.ConstraintName == "person_name_claims_pkey";

    public async Task<ArchiveStatus> SetArchivedAsAdministratorAsync(Guid communityId, Guid personId, Guid userId,
        bool archived, ArchiveInput input, DateTimeOffset at, CancellationToken cancellationToken)
    {
        if (input.Version < 1 || input.Version == long.MaxValue) throw new DomainRuleException("version.invalid");
        var audit = new ArchiveAudit(communityId, ArchiveAudit.PersonTarget, personId, input.Version + 1,
            archived ? ArchiveAudit.Archived : ArchiveAudit.Restored, userId, at, input.Reason);
        await using var transaction = await Context.Database.BeginTransactionAsync(cancellationToken);
        await CommunityUserRepository.LockAsync(Context, communityId, cancellationToken);
        var today = await CommunityCalendar.TodayAsAdministratorAsync(Context, communityId, userId, at, cancellationToken);
        if (!today.HasValue) return ArchiveStatus.NotFound;
        var query = Authorized(communityId, userId).Where(person => person.Id == personId);
        var current = await query.AsNoTracking().Select(person => new { person.Version, person.IsArchived })
            .SingleOrDefaultAsync(cancellationToken);
        if (current is null) return ArchiveStatus.NotFound;
        if (current.Version != input.Version || current.IsArchived == archived) return ArchiveStatus.Conflict;
        if (archived && (await Context.Ownerships.AnyAsync(item => item.CommunityId == communityId &&
                item.PersonId == personId && !item.IsSuperseded && (item.ValidTo == null || item.ValidTo >= today.Value),
                cancellationToken) ||
            await Context.CommunityMemberships.AnyAsync(member => member.CommunityId == communityId &&
                member.PersonId == personId, cancellationToken) ||
            await Context.BoardSeats.AnyAsync(seat => seat.CommunityId == communityId && seat.PersonId == personId &&
                seat.RevisionId == Context.BoardRevisions
                    .Where(revision => revision.CommunityId == communityId && revision.Confirmed)
                    .OrderByDescending(revision => revision.Version).Select(revision => revision.Id).FirstOrDefault(),
                cancellationToken)))
            return ArchiveStatus.InUse;
        var changed = await query.Where(person => person.Version == input.Version && person.IsArchived != archived)
            .ExecuteUpdateAsync(update => update.SetProperty(person => person.IsArchived, archived)
                .SetProperty(person => person.Version, person => person.Version + 1), cancellationToken);
        if (changed == 0) return ArchiveStatus.Conflict;
        Context.ArchiveAudits.Add(audit);
        await Context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ArchiveStatus.Updated;
    }
}
