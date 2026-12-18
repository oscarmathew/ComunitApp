using System.Data;
using ComunitApp.Application.Collections;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Communities;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Collections;

public sealed class CollectionScheduleRepository(CommunityDbContext db)
    : BaseRepository<Community>(db), ICollectionScheduleRepository
{
    private sealed record Account(Guid Id, string Name);
    private sealed record Row(int Version, int LeadBusinessDays, int SafetyBusinessDays, TimeOnly Cutoff, string TimeZoneId,
        string Calendar, int Signatures, string? ConfirmationReference, Guid UpdatedBy, string? UpdatedByName,
        DateTimeOffset UpdatedAt);
    private sealed record Terms(int LeadBusinessDays, TimeOnly Cutoff, string TimeZoneId, string Calendar, int Signatures,
        string? ConfirmationReference);

    public async Task<CollectionScheduleView?> GetAsync(Guid community, Guid account, Guid actor, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var bank = await Context.BankAccounts
            .Where(b => b.CommunityId == community && b.Id == account && Context.CanAdminister(community, actor))
            .Select(b => new Account(b.Id, b.Name)).SingleOrDefaultAsync(ct);
        if (bank is null) return null;
        var row = await Context.Database.SqlQuery<Row>($"""
            SELECT s.version AS "Version", s.lead_days::int AS "LeadBusinessDays", s.safety_days::int AS "SafetyBusinessDays",
                s.cutoff AS "Cutoff", s.time_zone AS "TimeZoneId", s.calendar AS "Calendar", s.signatures::int AS "Signatures",
                s.confirmation_reference AS "ConfirmationReference", s.actor AS "UpdatedBy",
                (SELECT p."Name" FROM "CommunityMemberships" m
                    JOIN "People" p ON p."CommunityId"=m."CommunityId" AND p."Id"=m."PersonId"
                    WHERE m."CommunityId"=s.community AND m."UserId"=s.actor LIMIT 1) AS "UpdatedByName",
                s.recorded_at AS "UpdatedAt"
            FROM sepa_bank_schedules s
            WHERE s.community={community} AND s.account={account} AND comunitapp_can_administer(s.community,{actor})
            ORDER BY s.version DESC LIMIT 1
            """).SingleOrDefaultAsync(ct);
        await tx.CommitAsync(ct);
        return new(bank.Id, bank.Name, row?.Version ?? 0, row is null ? null : new(row.LeadBusinessDays,
            row.SafetyBusinessDays, row.Cutoff, row.TimeZoneId, row.Calendar, row.Signatures, row.ConfirmationReference,
            row.UpdatedBy, row.UpdatedByName, row.UpdatedAt), null);
    }

    public async Task<Outcome<int>> SaveAsync(Guid community, Guid account, Guid actor, SaveCollectionSchedule input,
        CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await CommunityUserRepository.LockAsync(Context, community, ct);
        if (!await Context.BankAccounts.AnyAsync(b => b.CommunityId == community && b.Id == account
                && Context.CanAdminister(community, actor), ct))
            return Outcome<int>.Fail(Failure.NotFound);
        var current = await Context.Database.SqlQuery<int>($"""
            SELECT coalesce(max(version),0) AS "Value" FROM sepa_bank_schedules WHERE community={community} AND account={account}
            """).SingleAsync(ct);
        if (current != input.ExpectedVersion) return Outcome<int>.Fail(Failure.Conflict);

        // A bank confirmation covers the contractual terms it was given for. New terms keep no confirmation
        // unless a new one is recorded; the internal safety margin is not a bank term.
        if (current > 0 && input.ConfirmationReference is { } reference)
        {
            var terms = await Context.Database.SqlQuery<Terms>($"""
                SELECT lead_days::int AS "LeadBusinessDays", cutoff AS "Cutoff", time_zone AS "TimeZoneId",
                    calendar AS "Calendar", signatures::int AS "Signatures", confirmation_reference AS "ConfirmationReference"
                FROM sepa_bank_schedules WHERE community={community} AND account={account} AND version={current}
                """).SingleAsync(ct);
            if (string.Equals(terms.ConfirmationReference, reference, StringComparison.Ordinal) &&
                terms with { ConfirmationReference = null } != new Terms(input.LeadBusinessDays, input.Cutoff,
                    input.TimeZoneId, input.Calendar, input.Signatures, null))
                return Outcome<int>.Invalid("confirmationReference", "sepa.schedule.confirmation.inherited");
        }

        var version = current + 1;
        var written = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO sepa_bank_schedules(community,account,version,lead_days,safety_days,cutoff,time_zone,calendar,
                signatures,confirmation_reference,actor)
            SELECT {community},{account},{version},{input.LeadBusinessDays},{input.SafetyBusinessDays},{input.Cutoff},
                {input.TimeZoneId},{input.Calendar},{input.Signatures},{input.ConfirmationReference},{actor}
            WHERE comunitapp_can_administer({community},{actor})
            """, ct);
        if (written != 1) return Outcome<int>.Fail(Failure.NotFound);
        await tx.CommitAsync(ct);
        return Outcome<int>.Success(version);
    }
}
