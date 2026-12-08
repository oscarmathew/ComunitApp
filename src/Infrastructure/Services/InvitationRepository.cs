using ComunitApp.Application.Common;
using System.Security.Cryptography;
using System.Text;
using ComunitApp.Application.Invitations;
using ComunitApp.Domain.Communities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace ComunitApp.Infrastructure.Services;

public sealed class InvitationTokens : IInvitationTokens
{
    public string Create() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

public sealed class InvitationRepository(CommunityDbContext db) : BaseRepository<CommunityInvitation>(db), IInvitationRepository
{
    private IQueryable<CommunityInvitation> Eligible(string hash, DateTimeOffset now) =>
        Context.CommunityInvitations.Where(item => item.TokenHash == hash && item.PersonId != null && item.RevokedAt == null && item.AcceptedAt == null &&
            item.ExpiresAt > now && Context.CommunityMemberships.Any(member => member.CommunityId == item.CommunityId && member.UserId == item.IssuedByUserId && member.IsEnabled && member.IsAdministrator) &&
            Context.People.Any(p => p.CommunityId == item.CommunityId && p.Id == item.PersonId) &&
            !Context.CommunityMemberships.IgnoreQueryFilters().Any(m => m.CommunityId == item.CommunityId && m.PersonId == item.PersonId));

    public async Task<bool> AddAsAdministratorAsync(CommunityInvitation invitation, DateTimeOffset issuedAt, CancellationToken cancellationToken)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(cancellationToken);
        await CommunityUserRepository.LockAsync(Context, invitation.CommunityId, cancellationToken);
        if (!await Context.CommunityMemberships.AnyAsync(m => m.CommunityId == invitation.CommunityId && m.UserId == invitation.IssuedByUserId && m.IsAdministrator, cancellationToken) ||
            !await Context.People.AnyAsync(p => p.CommunityId == invitation.CommunityId && p.Id == invitation.PersonId, cancellationToken) ||
            await Context.CommunityMemberships.IgnoreQueryFilters().AnyAsync(m => m.CommunityId == invitation.CommunityId && m.PersonId == invitation.PersonId, cancellationToken)) return false;
        var old = await Context.CommunityInvitations.AsNoTracking().Where(i => i.CommunityId == invitation.CommunityId && i.PersonId == invitation.PersonId && i.AcceptedAt == null && i.RevokedAt == null).ToListAsync(cancellationToken);
        foreach (var item in old)
        {
            await Context.CommunityInvitations.Where(i => i.Id == item.Id).ExecuteUpdateAsync(set => set.SetProperty(i => i.RevokedAt, issuedAt).SetProperty(i => i.Version, i => i.Version + 1), cancellationToken);
            Context.CommunityAccessAudits.Add(new(invitation.CommunityId, invitation.PersonId!.Value, item.Id, "Invitation", item.Version + 1, "InvitationRevoked", invitation.IssuedByUserId, "Administrator", issuedAt, "Substituïda per una nova invitació"));
        }
        var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "CommunityInvitations" ("Id", "CommunityId", "IssuedByUserId", "PersonId", "Email", "TokenHash", "ExpiresAt", "AcceptedAt", "RevokedAt", "Version")
            SELECT {invitation.Id}, {invitation.CommunityId}, {invitation.IssuedByUserId}, {invitation.PersonId}, {invitation.Email}, {invitation.TokenHash}, {invitation.ExpiresAt}, NULL, NULL, 1
            WHERE EXISTS(SELECT 1 FROM "CommunityMemberships" WHERE "CommunityId"={invitation.CommunityId} AND "UserId"={invitation.IssuedByUserId} AND "IsEnabled" AND "IsAdministrator")
            AND EXISTS(SELECT 1 FROM "People" WHERE "CommunityId"={invitation.CommunityId} AND "Id"={invitation.PersonId})
            AND NOT EXISTS(SELECT 1 FROM "CommunityMemberships" WHERE "CommunityId"={invitation.CommunityId} AND "PersonId"={invitation.PersonId})
            """, cancellationToken);
        if (inserted == 0) return false;
        Context.CommunityAccessAudits.Add(new(invitation.CommunityId, invitation.PersonId!.Value, invitation.Id, "Invitation", 1, "Invited", invitation.IssuedByUserId, "Administrator", issuedAt, "Invitació d'accés sol·licitada"));
        await Context.SaveChangesAsync(cancellationToken); await tx.CommitAsync(cancellationToken); return true;
    }
    public Task<CommunityInvitation?> FindEligibleAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken) =>
        Eligible(tokenHash, now).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
    public async Task<IApplicationTransaction> BeginAsync(Guid communityId, CancellationToken cancellationToken)
    {
        var tx = await Context.Database.BeginTransactionAsync(cancellationToken);
        try { await CommunityUserRepository.LockAsync(Context, communityId, cancellationToken); return new InvitationTransaction(tx); }
        catch { await tx.DisposeAsync(); throw; }
    }
    public async Task<bool> ConsumeEligibleAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken) =>
        await Eligible(tokenHash, now).ExecuteUpdateAsync(update => update.SetProperty(item => item.AcceptedAt, now).SetProperty(item => item.Version, item => item.Version + 1), cancellationToken) != 0;
    public async Task EnsureMembershipAsync(CommunityInvitation invitation, Guid userId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var old = await Context.CommunityMemberships.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(m => m.CommunityId == invitation.CommunityId && m.UserId == userId, cancellationToken);
        if (old is not null) throw new PersistenceConflictException(new InvalidOperationException("Account already linked in this community."));
        Context.CommunityMemberships.Add(new CommunityMembership(invitation.CommunityId, userId, invitation.PersonId!.Value));
        Context.CommunityAccessAudits.Add(new(invitation.CommunityId, invitation.PersonId.Value, userId, "Membership", 1, "Granted", userId, "Invitation", at, "Invitació acceptada", true, false));
        Context.CommunityAccessAudits.Add(new(invitation.CommunityId, invitation.PersonId.Value, invitation.Id, "Invitation", invitation.Version + 1, "Accepted", userId, "Invitation", at, "Invitació acceptada"));
        try { await Context.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) { throw new PersistenceConflictException(error); }
    }

    private sealed class InvitationTransaction(IDbContextTransaction transaction) : IApplicationTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken) => transaction.CommitAsync(cancellationToken);
        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
