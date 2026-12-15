using ComunitApp.Application.Communities;
using ComunitApp.Domain.Communities;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Services;

public sealed class CommunitySetupRepository(CommunityDbContext db) : BaseRepository<CommunitySetup>(db), ICommunitySetupRepository
{
    public Task<SetupSnapshot?> ReadAsAdministratorAsync(Guid communityId, Guid actor, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return ReadOnlyQuery
            .Where(setup => setup.CommunityId == communityId && Context.CanAdminister(communityId, actor))
            .Select(setup => new SetupSnapshot(
                setup.Status, setup.CurrentStep, setup.Skipped, setup.Version, setup.ActivatedAt,
                Context.Properties.LongCount(p => p.CommunityId == communityId && !p.IsArchived),
                Context.People.LongCount(p => p.CommunityId == communityId && !p.IsArchived),
                Context.Properties.LongCount(p => p.CommunityId == communityId && !p.IsArchived &&
                    !Context.Ownerships.Any(o => o.CommunityId == communityId && o.PropertyId == p.Id &&
                        !o.IsSuperseded && (o.ValidTo == null || o.ValidTo >= today))),
                Context.BoardRevisions.LongCount(b => b.CommunityId == communityId && b.Confirmed),
                Context.BankAccounts.LongCount(a => a.CommunityId == communityId),
                Context.ExpenseCategories.LongCount(c => c.CommunityId == communityId),
                Context.AllocationRules.LongCount(r => r.CommunityId == communityId),
                Context.BudgetEntries.Where(b => b.Community == communityId).Select(b => b.StartDate).Distinct().LongCount(),
                Context.BudgetEntries.Where(b => b.Community == communityId && b.Approved).Select(b => b.StartDate).Distinct().LongCount(),
                Context.DuesSettings.Where(d => d.Community == communityId).Select(d => d.StartDate).Distinct().LongCount(),
                Context.CommunityInvitations.LongCount(i => i.CommunityId == communityId && i.RevokedAt == null),
                Context.CommunityMemberships.LongCount(m => m.CommunityId == communityId && !m.IsAdministrator)))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public Task<SetupWriteStatus> SaveProgressAsync(Guid communityId, Guid actor, SetupProgressInput input, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        WriteAsync(communityId, actor, input.Version, setup => setup.SaveProgress(input.CurrentStep, input.Skipped ?? [], actor, now),
            cancellationToken);

    public Task<SetupWriteStatus> ActivateAsync(Guid communityId, Guid actor, long version, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        WriteAsync(communityId, actor, version, setup => setup.Activate(actor, now), cancellationToken);

    private async Task<SetupWriteStatus> WriteAsync(Guid communityId, Guid actor, long version, Action<CommunitySetup> change,
        CancellationToken cancellationToken)
    {
        var setup = await Context.CommunitySetups
            .Where(item => item.CommunityId == communityId && Context.CanAdminister(communityId, actor))
            .SingleOrDefaultAsync(cancellationToken);
        if (setup is null) return SetupWriteStatus.NotFound;
        if (setup.IsActive) return SetupWriteStatus.AlreadyActive;
        if (setup.Version != version) return SetupWriteStatus.Conflict;
        change(setup);
        try
        {
            await Context.SaveChangesAsync(cancellationToken);
            return SetupWriteStatus.Written;
        }
        catch (DbUpdateConcurrencyException)
        {
            Context.ChangeTracker.Clear();
            return SetupWriteStatus.Conflict;
        }
    }
}
