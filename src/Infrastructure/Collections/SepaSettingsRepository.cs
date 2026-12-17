using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Banking;
using ComunitApp.Infrastructure.Finance;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComunitApp.Infrastructure.Collections;

public sealed class SepaSettingsRepository(CommunityDbContext db, SepaIbanProtection protection)
    : BaseRepository<SepaCreditorProfile>(db), ISepaSettingsRepository
{
    private IQueryable<SepaCreditorProfile> Authorized(Guid community, Guid actor) =>
        ReadOnlyQuery.Where(row => row.CommunityId == community && Context.CanAdminister(community, actor));

    private Task<SepaCreditorProfile?> CurrentAsync(Guid community, Guid actor, CancellationToken ct) =>
        Authorized(community, actor).OrderByDescending(row => row.Version).FirstOrDefaultAsync(ct);

    public async Task<SepaSettingsView?> GetAsync(Guid community, Guid actor, CancellationToken ct)
    {
        if (!await Context.Communities.AnyAsync(row => row.Id == community && Context.CanAdminister(community, actor), ct))
            return null;
        var profile = await CurrentAsync(community, actor, ct);
        return profile is null ? SepaSettingsView.NotConfigured : await ViewAsync(profile, ct);
    }

    public async Task<Outcome<SepaSettingsView>> SaveAsync(
        Guid community, Guid actor, SaveSepaSettings input, DateTimeOffset now, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(Context, community, ct);
        if (!await Context.Communities.AnyAsync(row => row.Id == community && Context.CanAdminister(community, actor), ct))
            return Outcome<SepaSettingsView>.Fail(Failure.NotFound);
        if (!await Context.BankAccounts.AnyAsync(row => row.CommunityId == community && row.Id == input.BankAccountId, ct))
            return Outcome<SepaSettingsView>.Invalid("bankAccountId", "sepa.settings.account.notFound");

        var current = await CurrentAsync(community, actor, ct);
        var currentVersion = current?.Version ?? 0;
        if (current is not null && Same(current, input) && (currentVersion == input.ExpectedVersion ||
            (currentVersion == input.ExpectedVersion + 1 && await IsRetryAsync(current, input, actor, ct))))
            return Outcome<SepaSettingsView>.Success(await ViewAsync(current, ct));
        if (currentVersion != input.ExpectedVersion)
            return Outcome<SepaSettingsView>.Fail(Failure.Conflict);

        byte[] envelope;
        string ending;
        if (input.Iban is not null)
        {
            envelope = protection.ProtectCreditorAccount(community, input.BankAccountId, input.Iban);
            ending = input.Iban[^4..];
        }
        else if (current is not null && current.BankAccountId == input.BankAccountId)
        {
            envelope = current.ProtectedIban;
            ending = current.IbanEnding;
        }
        else return Outcome<SepaSettingsView>.Invalid("iban", "sepa.iban.required");

        var profile = new SepaCreditorProfile(community, input.ExpectedVersion + 1, input.BankAccountId, input.CreditorName,
            input.CreditorIdentifier, input.PresenterName, input.PresenterIdentifier, envelope, ending, actor, now);
        try
        {
            // The SQL guard re-checks administration at insert time; membership changes use a different lock.
            var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "SepaCreditorProfiles" ("CommunityId", "Version", "BankAccountId", "CreditorName",
                    "CreditorIdentifier", "PresenterName", "PresenterIdentifier", "ProtectedIban", "IbanEnding",
                    "CreatedBy", "CreatedAt")
                SELECT {profile.CommunityId}, {profile.Version}, {profile.BankAccountId}, {profile.CreditorName},
                    {profile.CreditorIdentifier}, {profile.PresenterName}, {profile.PresenterIdentifier},
                    {profile.ProtectedIban}, {profile.IbanEnding}, {profile.CreatedBy}, {profile.CreatedAt}
                WHERE comunitapp_can_administer({community}, {actor})
                """, ct);
            if (inserted == 0) return Outcome<SepaSettingsView>.Fail(Failure.NotFound);
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return Outcome<SepaSettingsView>.Fail(Failure.Conflict);
        }

        var saved = await CurrentAsync(community, actor, ct);
        if (saved?.Version != profile.Version) return Outcome<SepaSettingsView>.Fail(Failure.NotFound);
        var view = await ViewAsync(saved, ct);
        await tx.CommitAsync(ct);
        return Outcome<SepaSettingsView>.Success(view);
    }

    // The current version answers a lost response only if this request would have produced it.
    // Without an IBAN, the request kept the expected version's account, so the envelope must be unchanged.
    private async Task<bool> IsRetryAsync(SepaCreditorProfile current, SaveSepaSettings input, Guid actor, CancellationToken ct)
    {
        if (input.Iban is not null) return true;
        var expected = await Authorized(current.CommunityId, actor).Where(row => row.Version == input.ExpectedVersion)
            .Select(row => new { row.BankAccountId, row.ProtectedIban }).SingleOrDefaultAsync(ct);
        return expected is not null && expected.BankAccountId == current.BankAccountId &&
            expected.ProtectedIban.AsSpan().SequenceEqual(current.ProtectedIban);
    }

    private bool Same(SepaCreditorProfile current, SaveSepaSettings input) =>
        current.BankAccountId == input.BankAccountId && current.CreditorName == input.CreditorName &&
        current.CreditorIdentifier == input.CreditorIdentifier && current.PresenterName == input.PresenterName &&
        current.PresenterIdentifier == input.PresenterIdentifier &&
        (input.Iban is null || protection.MatchesCreditorAccount(current.CommunityId, current.BankAccountId, current.ProtectedIban, input.Iban));

    private async Task<SepaSettingsView> ViewAsync(SepaCreditorProfile row, CancellationToken ct)
    {
        var account = await Context.BankAccounts.AsNoTracking()
            .Where(a => a.CommunityId == row.CommunityId && a.Id == row.BankAccountId).Select(a => a.Name).SingleAsync(ct);
        return new(row.Version, row.BankAccountId, account, row.CreditorName, row.CreditorIdentifier, row.PresenterName,
            row.PresenterIdentifier, "•••• " + row.IbanEnding, row.CreatedBy, row.CreatedAt);
    }
}
