using System.Data;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Communities;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed class ReceiptAccountRepository(CommunityDbContext db) : BaseRepository<Community>(db), IReceiptAccountRepository
{
    private sealed record Pending(Guid Id, Guid Property, string PropertyName, string PayerName, DateOnly DueDate,
        decimal Amount, decimal Remaining, Guid AccountId, string AccountName, int Version, bool Reserved, bool Paid);
    private sealed record State(Guid Property, int Version, Guid? Account, bool Reserved, bool Paid);

    public async Task<ReceiptAccountReview?> PendingAsync(Guid community, Guid actor, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await Context.Communities.AnyAsync(c => c.Id == community && Context.CanAdminister(community, actor), ct))
            return null;
        var accounts = await Context.BankAccounts.Where(b => b.CommunityId == community)
            .OrderBy(b => b.Name).ThenBy(b => b.Id).Select(b => new ReceiptAccountOption(b.Id, b.Name)).ToListAsync(ct);
        var profile = (await Context.Database.SqlQuery<Guid>($"""
            SELECT "BankAccountId" AS "Value" FROM "SepaCreditorProfiles"
            WHERE "CommunityId"={community} ORDER BY "Version" DESC LIMIT 1
            """).ToListAsync(ct)).Cast<Guid?>().SingleOrDefault();
        // Without a creditor profile there is no SEPA account to compare with, so nothing is flagged.
        if (profile is not Guid target) return new(null, accounts, [], false);

        var rows = await Context.Database.SqlQuery<Pending>($"""
            SELECT r.id AS "Id", r.property AS "Property", r.property_name AS "PropertyName", r.payer_name AS "PayerName",
                r.due_date AS "DueDate", r.amount AS "Amount", r.remaining AS "Remaining", r.account AS "AccountId",
                b."Name" AS "AccountName", coalesce(a.version,0) AS "Version",
                EXISTS (SELECT 1 FROM sepa_batch_lines l WHERE l.community=r.community AND l.ordinary=r.id
                    AND l.released_at IS NULL) AS "Reserved",
                EXISTS (SELECT 1 FROM active_payments p WHERE p.community=r.community AND p.ordinary=r.id) AS "Paid"
            FROM receipt_balances r
            JOIN "BankAccounts" b ON b."CommunityId"=r.community AND b."Id"=r.account
            LEFT JOIN ordinary_receipt_current_accounts a ON a.community=r.community AND a.receipt=r.id
            WHERE r.community={community} AND r.kind='Ordinary' AND r.remaining>0 AND r.account<>{target}
                AND comunitapp_can_administer(r.community,{actor})
            ORDER BY r.due_date, r.property_name, r.property, r.id
            LIMIT {ReceiptAccountService.Limit + 1}
            """).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(target, accounts, rows.Take(ReceiptAccountService.Limit).Select(r => new ReceiptAccountMismatch(
            r.Id, r.Property, r.PropertyName, r.PayerName, r.DueDate, EuroMoney.Text(r.Amount), EuroMoney.Text(r.Remaining),
            r.AccountId, r.AccountName, r.Version, r.Reserved ? "batch" : r.Paid ? "paid" : null)).ToList(),
            rows.Count > ReceiptAccountService.Limit);
    }

    public async Task<IReadOnlyList<ReceiptAccountRevision>?> HistoryAsync(Guid community, Guid id, Guid actor, CancellationToken ct)
    {
        var rows = await Context.Database.SqlQuery<ReceiptAccountRevision>($"""
            SELECT x.*, (SELECT p."Name" FROM "CommunityMemberships" m
                    JOIN "People" p ON p."CommunityId"=m."CommunityId" AND p."Id"=m."PersonId"
                    WHERE m."CommunityId"={community} AND m."UserId"=x."Actor" LIMIT 1) AS "ActorName"
            FROM (
                SELECT 0 AS "Version", d.account AS "AccountId", b."Name" AS "AccountName",
                    NULL::uuid AS "PreviousAccountId", NULL::text AS "PreviousAccountName", NULL::text AS "Reason",
                    o.actor AS "Actor", o.issued_at AS "RecordedAt"
                FROM ordinary_receipts o JOIN original_issued_receipts d ON d.kind='Ordinary'
                    AND d.community=o.community AND d.property=o.property AND d.id=o.id
                JOIN "BankAccounts" b ON b."CommunityId"=d.community AND b."Id"=d.account
                WHERE o.community={community} AND o.id={id} AND comunitapp_can_administer(o.community,{actor})
                UNION ALL
                SELECT h.version, h.account, b."Name", h.previous_account, p."Name", h.reason, h.actor, h.recorded_at
                FROM ordinary_receipt_accounts h
                JOIN "BankAccounts" b ON b."CommunityId"=h.community AND b."Id"=h.account
                JOIN "BankAccounts" p ON p."CommunityId"=h.community AND p."Id"=h.previous_account
                WHERE h.community={community} AND h.receipt={id} AND comunitapp_can_administer(h.community,{actor})
            ) x
            ORDER BY x."Version" DESC
            """).ToListAsync(ct);
        return rows.Any(r => r.Version == 0) ? rows : null;
    }

    public async Task<Outcome<int>> ChangeAsync(Guid community, Guid id, Guid actor, ReceiptAccountInput input, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await CommunityUserRepository.LockAsync(Context, community, ct);
        await FinancialPersistence.LockAsync(Context, community, ct);
        // Cancelled receipts are not issued, so their account is null and they cannot be moved.
        var state = await Context.Database.SqlQuery<State>($"""
            SELECT o.property AS "Property", coalesce(c.version,0) AS "Version", i.account AS "Account",
                EXISTS (SELECT 1 FROM sepa_batch_lines l WHERE l.community=o.community AND l.ordinary=o.id
                    AND l.released_at IS NULL) AS "Reserved",
                EXISTS (SELECT 1 FROM active_payments p WHERE p.community=o.community AND p.ordinary=o.id) AS "Paid"
            FROM ordinary_receipts o
            LEFT JOIN issued_receipts i ON i.community=o.community AND i.kind='Ordinary' AND i.property=o.property AND i.id=o.id
            LEFT JOIN ordinary_receipt_current_accounts c ON c.community=o.community AND c.receipt=o.id
            WHERE o.community={community} AND o.id={id} AND comunitapp_can_administer(o.community,{actor})
            """).SingleOrDefaultAsync(ct);
        if (state is null) return Outcome<int>.Fail(Failure.NotFound);

        var version = input.Version + 1;
        var replay = await Context.Database.SqlQuery<bool?>($"""
            SELECT receipt={id} AND actor={actor} AND version={version} AND account={input.AccountId}
                AND reason={input.Reason} AS "Value"
            FROM ordinary_receipt_accounts WHERE community={community} AND request_id={input.RequestId}
            """).SingleOrDefaultAsync(ct);
        if (replay.HasValue) return replay.Value ? Outcome<int>.Success(version) : Outcome<int>.Fail(Failure.Conflict);

        if (state.Account is not Guid current || state.Version != input.Version) return Outcome<int>.Fail(Failure.Conflict);
        if (current == input.AccountId) return Outcome<int>.Invalid("accountId", "receipt.account.same");
        if (!await Context.BankAccounts.AnyAsync(b => b.CommunityId == community && b.Id == input.AccountId, ct))
            return Outcome<int>.Invalid("accountId", "receipt.account.target.invalid");
        // Lines in a saved batch and any payment or return must be reviewed before changing the account.
        if (state.Reserved) return Outcome<int>.Invalid("receipt", "receipt.account.batch");
        if (state.Paid) return Outcome<int>.Invalid("receipt", "receipt.account.paid");

        var written = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO ordinary_receipt_accounts(community,property,receipt,version,request_id,account,previous_account,reason,actor)
            SELECT {community},{state.Property},{id},{version},{input.RequestId},{input.AccountId},{current},{input.Reason},{actor}
            WHERE comunitapp_can_administer({community},{actor})
            """, ct);
        if (written != 1) return Outcome<int>.Fail(Failure.NotFound);
        await tx.CommitAsync(ct);
        return Outcome<int>.Success(version);
    }
}
