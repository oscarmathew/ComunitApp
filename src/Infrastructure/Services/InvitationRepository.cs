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

public sealed class InvitationRepository(CommunityDbContext db) : IInvitationRepository
{
    private IQueryable<CommunityInvitation> Eligible(string hash, DateTimeOffset now) =>
        db.CommunityInvitations.Where(item => item.TokenHash == hash && item.AcceptedAt == null &&
            item.ExpiresAt > now && db.CommunityMemberships.Any(member =>
                member.CommunityId == item.CommunityId && member.UserId == item.IssuedByUserId && member.IsAdministrator));

    public async Task AddAsync(CommunityInvitation invitation, CancellationToken cancellationToken)
    {
        db.CommunityInvitations.Add(invitation);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<CommunityInvitation?> FindEligibleAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken) =>
        Eligible(tokenHash, now).AsNoTracking().SingleOrDefaultAsync(cancellationToken);

    public async Task<IApplicationTransaction> BeginAsync(CancellationToken cancellationToken) =>
        new InvitationTransaction(await db.Database.BeginTransactionAsync(cancellationToken));

    public async Task<bool> ConsumeEligibleAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken) =>
        await Eligible(tokenHash, now).ExecuteUpdateAsync(update => update.SetProperty(item => item.AcceptedAt, now),
            cancellationToken) != 0;

    public async Task EnsureMembershipAsync(Guid communityId, Guid userId, CancellationToken cancellationToken)
    {
        if (await db.CommunityMemberships.AnyAsync(item => item.CommunityId == communityId &&
            item.UserId == userId, cancellationToken)) return;
        db.CommunityMemberships.Add(new CommunityMembership { CommunityId = communityId, UserId = userId });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new PersistenceConflictException(exception);
        }
    }

    private sealed class InvitationTransaction(IDbContextTransaction transaction) : IApplicationTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken) => transaction.CommitAsync(cancellationToken);
        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
