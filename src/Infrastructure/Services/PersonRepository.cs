using ComunitApp.Application.Common;
using ComunitApp.Application.People;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Services;

public sealed class PersonRepository(CommunityDbContext db) : BaseRepository<Person>(db), IPersonRepository
{
    private IQueryable<Person> Authorized(Guid communityId, Guid userId) =>
        Context.People.Where(person => person.CommunityId == communityId &&
            Context.CommunityMemberships.Any(member => member.CommunityId == person.CommunityId &&
                member.UserId == userId && member.IsAdministrator));

    public async Task<IReadOnlyList<PersonDetails>> ListAsAdministratorAsync(Guid communityId, Guid userId,
        PageQuery page, CancellationToken cancellationToken)
    {
        var query = Authorized(communityId, userId).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(page.Search)) query = query.Where(person => person.Name.Contains(page.Search));
        var ordered = (page.SortBy, page.Descending) switch
        {
            ("email", false) => query.OrderBy(person => person.Email),
            ("email", true) => query.OrderByDescending(person => person.Email),
            (_, true) => query.OrderByDescending(person => person.Name),
            _ => query.OrderBy(person => person.Name),
        };
        return await ordered.ThenBy(person => person.Id)
            .Skip(page.Offset).Take(page.Limit)
            .Select(person => new PersonDetails(person.Id, person.Name, person.Email, person.Version))
            .ToListAsync(cancellationToken);
    }

    public Task<PersonDetails?> GetAsAdministratorAsync(Guid communityId, Guid personId, Guid userId,
        CancellationToken cancellationToken) =>
        Authorized(communityId, userId).AsNoTracking().Where(person => person.Id == personId)
            .Select(person => new PersonDetails(person.Id, person.Name, person.Email, person.Version))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<bool> AddAsAdministratorAsync(Person person, Guid userId, CancellationToken cancellationToken) =>
        await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "People" ("CommunityId", "Id", "Name", "Email", "Version")
            SELECT {person.CommunityId}, {person.Id}, {person.Name}, {person.Email}, {person.Version}
            WHERE EXISTS (SELECT 1 FROM "CommunityMemberships" WHERE "CommunityId" = {person.CommunityId}
                AND "UserId" = {userId} AND "IsEnabled" AND "IsAdministrator")
            """, cancellationToken) != 0;

    public async Task<WriteStatus> UpdateAsAdministratorAsync(Guid communityId, Guid personId, Guid userId,
        PersonInput input, CancellationToken cancellationToken)
    {
        var validated = new Person(communityId, personId, input.Name, input.Email);
        if (input.Version < 1 || input.Version == long.MaxValue) throw new DomainRuleException("version.invalid");
        var query = Authorized(communityId, userId).Where(person => person.Id == personId);
        var changed = await query.Where(person => person.Version == input.Version).ExecuteUpdateAsync(update =>
            update.SetProperty(person => person.Name, validated.Name)
                .SetProperty(person => person.Email, validated.Email)
                .SetProperty(person => person.Version, person => person.Version + 1), cancellationToken);
        if (changed != 0) return WriteStatus.Updated;
        return await query.AnyAsync(cancellationToken) ? WriteStatus.Conflict : WriteStatus.NotFound;
    }
}
