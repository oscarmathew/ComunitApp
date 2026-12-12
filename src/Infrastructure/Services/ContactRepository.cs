using ComunitApp.Application.Common;
using ComunitApp.Application.Contacts;
using ComunitApp.Domain.Communities;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Services;

public sealed class ContactRepository(CommunityDbContext db) : BaseRepository<Contact>(db), IContactRepository
{
    public async Task<IReadOnlyList<ContactDetails>> ListAsync(Guid communityId, PageQuery page, bool includeArchived, bool preferredOnly,
        CancellationToken cancellationToken)
    {
        var query = ReadOnlyQuery.Where(item => item.CommunityId == communityId && (includeArchived || !item.IsArchived) && (!preferredOnly || item.IsPreferred));
        if (!string.IsNullOrWhiteSpace(page.Search))
            query = query.Where(item => item.Name.Contains(page.Search) || item.Trade.Contains(page.Search));
        var ordered = (page.SortBy, page.Descending) switch
        {
            ("trade", false) => query.OrderBy(item => item.Trade).ThenBy(item => item.Name),
            ("trade", true) => query.OrderByDescending(item => item.Trade).ThenBy(item => item.Name),
            (_, true) => query.OrderByDescending(item => item.Name),
            _ => query.OrderBy(item => item.Name),
        };
        return await ordered.ThenBy(item => item.Id).Skip(page.Offset).Take(page.Limit)
            .Select(item => new ContactDetails(item.Id, item.Name, item.Trade, item.Phone, item.Email, item.Notes,
                item.Version, item.IsArchived, item.IsPreferred))
            .ToListAsync(cancellationToken);
    }

    public Task<ContactDetails?> GetAsync(Guid communityId, Guid contactId, CancellationToken cancellationToken) =>
        ReadOnlyQuery.Where(item => item.CommunityId == communityId && item.Id == contactId)
            .Select(item => new ContactDetails(item.Id, item.Name, item.Trade, item.Phone, item.Email, item.Notes,
                item.Version, item.IsArchived, item.IsPreferred))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<ContactWriteStatus> AddAsAdministratorAsync(Contact contact, Guid userId, CancellationToken cancellationToken)
    {
        // INSERT ... SELECT checks administration rights in the same statement that inserts the contact.
        var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Contacts" ("CommunityId", "Id", "Name", "Trade", "Phone", "Email", "Notes", "Version")
            SELECT {contact.CommunityId}, {contact.Id}, {contact.Name}, {contact.Trade}, {contact.Phone}, {contact.Email},
                {contact.Notes}, {contact.Version}
            WHERE comunitapp_can_administer({contact.CommunityId}, {userId})
            """, cancellationToken);
        return inserted == 0 ? ContactWriteStatus.NotFound : ContactWriteStatus.Updated;
    }

    public async Task<ContactWriteStatus> UpdateAsAdministratorAsync(Guid communityId, Guid contactId, Guid userId,
        ContactInput input, CancellationToken cancellationToken)
    {
        if (input.Version < 1) throw new DomainRuleException("version.invalid");
        var v = new Contact(communityId, contactId, input.Name, input.Trade, input.Phone, input.Email, input.Notes);
        var authorized = Context.Contacts.Where(item => item.CommunityId == communityId && item.Id == contactId &&
            Context.CanAdminister(item.CommunityId, userId));
        var changed = await authorized.Where(item => item.Version == input.Version)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.Name, v.Name)
                .SetProperty(item => item.IsPreferred, item => item.Trade == v.Trade && item.IsPreferred)
                .SetProperty(item => item.Trade, v.Trade).SetProperty(item => item.Phone, v.Phone)
                .SetProperty(item => item.Email, v.Email).SetProperty(item => item.Notes, v.Notes)
                .SetProperty(item => item.Version, item => item.Version + 1), cancellationToken);
        if (changed != 0) return ContactWriteStatus.Updated;
        return await authorized.AnyAsync(cancellationToken) ? ContactWriteStatus.Conflict : ContactWriteStatus.NotFound;
    }

    public async Task<ArchiveStatus> SetArchivedAsAdministratorAsync(Guid communityId, Guid contactId, Guid userId,
        bool archived, ArchiveInput input, DateTimeOffset at, CancellationToken cancellationToken)
    {
        if (input.Version < 1 || input.Version == long.MaxValue) throw new DomainRuleException("version.invalid");
        var audit = new ArchiveAudit(communityId, ArchiveAudit.ContactTarget, contactId, input.Version + 1,
            archived ? ArchiveAudit.Archived : ArchiveAudit.Restored, userId, at, input.Reason);
        await using var transaction = await Context.Database.BeginTransactionAsync(cancellationToken);
        var authorized = Context.Contacts.Where(item => item.CommunityId == communityId && item.Id == contactId &&
            Context.CanAdminister(item.CommunityId, userId));
        var current = await authorized.AsNoTracking().Select(item => new { item.Version, item.IsArchived })
            .SingleOrDefaultAsync(cancellationToken);
        if (current is null) return ArchiveStatus.NotFound;
        if (current.Version != input.Version || current.IsArchived == archived) return ArchiveStatus.Conflict;
        var changed = await authorized.Where(item => item.Version == input.Version && item.IsArchived != archived)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.IsArchived, archived)
                .SetProperty(item => item.IsPreferred, item => !archived && item.IsPreferred)
                .SetProperty(item => item.Version, item => item.Version + 1), cancellationToken);
        if (changed == 0) return ArchiveStatus.Conflict;
        Context.ArchiveAudits.Add(audit);
        await Context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ArchiveStatus.Updated;
    }

    public async Task<ContactWriteStatus> SetPreferredAsAdministratorAsync(Guid communityId, Guid contactId, Guid userId,
        bool preferred, long version, CancellationToken cancellationToken)
    {
        await using var transaction = await Context.Database.BeginTransactionAsync(cancellationToken);
        var authorized = Context.Contacts.Where(item => item.CommunityId == communityId && item.Id == contactId &&
            Context.CanAdminister(item.CommunityId, userId));
        var current = await authorized.AsNoTracking().Select(item => new { item.Version, item.IsArchived, item.Trade })
            .SingleOrDefaultAsync(cancellationToken);
        if (current is null) return ContactWriteStatus.NotFound;
        if (current.Version != version) return ContactWriteStatus.Conflict;
        if (preferred && current.IsArchived) return ContactWriteStatus.Archived;
        if (preferred)
            // Only one preferred contact per trade: demote the previous one before promoting this one.
            await Context.Contacts.Where(item => item.CommunityId == communityId && item.Trade == current.Trade &&
                    item.IsPreferred && item.Id != contactId)
                .ExecuteUpdateAsync(update => update.SetProperty(item => item.IsPreferred, false)
                    .SetProperty(item => item.Version, item => item.Version + 1), cancellationToken);
        var changed = await authorized.Where(item => item.Version == version)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.IsPreferred, preferred)
                .SetProperty(item => item.Version, item => item.Version + 1), cancellationToken);
        if (changed == 0) return ContactWriteStatus.Conflict;
        await transaction.CommitAsync(cancellationToken);
        return ContactWriteStatus.Updated;
    }
}
