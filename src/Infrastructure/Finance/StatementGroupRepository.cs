using System.Security.Cryptography;
using System.Text.Json;
using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Banking;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace ComunitApp.Infrastructure.Finance;

public sealed class StatementGroupRepository(CommunityDbContext db)
    : BaseRepository<StatementImportRow>(db), IStatementGroupRepository
{
    private Task<bool> AuthorizedAsync(Guid community, Guid account, Guid actor, CancellationToken ct) =>
        Context.BankAccounts.AnyAsync(a => a.CommunityId == community && a.Id == account &&
            Context.CanAdminister(community, actor), ct);

    private IQueryable<GroupCandidate> Candidates(Guid community, Guid account, Guid actor) =>
        Context.Database.SqlQuery<GroupCandidate>($"""
            SELECT s."Id",s."BatchId",s."Version",s."Date",s."Description",s."Emitter",s."SignedAmount" AS "Amount",
                h.label AS "Hint",h.guidance AS "Guidance",coalesce(h.individual,false) AS "Individual",
                (EXISTS (SELECT 1 FROM current_expenses e WHERE e."CommunityId"=s."CommunityId"
                    AND e."Amount"= -CASE WHEN s."ErrorCodes"='' THEN s."SignedAmount"::numeric END)
                 OR EXISTS (SELECT 1 FROM "StatementRows" o JOIN "StatementBatches" ob
                        ON ob."CommunityId"=o."CommunityId" AND ob."Id"=o."BatchId"
                    WHERE o."CommunityId"=s."CommunityId" AND ob."AccountId"=b."AccountId" AND o."Id"<>s."Id"
                        AND o."ErrorCodes"='' AND o."Date"=s."Date" AND o."SignedAmount"=s."SignedAmount"
                        AND o."Description"=s."Description" AND o."Reference" IS NOT DISTINCT FROM s."Reference")) AS "PossibleMatch"
            FROM "StatementRows" s JOIN "StatementBatches" b ON b."CommunityId"=s."CommunityId" AND b."Id"=s."BatchId"
            LEFT JOIN statement_review_hints h ON h.community=s."CommunityId" AND h.source_row=s."Id"
            WHERE s."CommunityId"={community} AND b."AccountId"={account} AND comunitapp_can_administer(s."CommunityId",{actor})
                AND s."Status"='Pending' AND s."ErrorCodes"='' AND s."Date" IS NOT NULL AND s."SignedAmount" IS NOT NULL
                AND NOT EXISTS (SELECT 1 FROM active_expense_payments p WHERE p.community=s."CommunityId" AND p.debit=s."Id")
                AND NOT EXISTS (SELECT 1 FROM active_payments p WHERE p.community=s."CommunityId" AND p.source_row=s."Id")
                AND NOT EXISTS (SELECT 1 FROM current_returns t WHERE t.community=s."CommunityId" AND t.debit=s."Id")
            """);

    public async Task<PageWindow<GroupCandidate>?> PendingAsync(Guid community, Guid account, Guid actor, int page, CancellationToken ct)
    {
        if (!await AuthorizedAsync(community, account, actor, ct)) return null;
        const int size = 500;
        var rows = await Candidates(community, account, actor).OrderByDescending(r => r.Date).ThenBy(r => r.Id)
            .Skip((page - 1) * size).Take(size + 1).ToListAsync(ct);
        return PageWindow<GroupCandidate>.From(rows, page, size);
    }

    public async Task<Outcome<int>> CreateAsync(Guid community, Guid account, Guid actor, GroupReviewInput input,
        DateTimeOffset at, CancellationToken ct)
    {
        await using var tx = await Context.Database.BeginTransactionAsync(ct);
        await FinancialPersistence.LockAsync(Context, community, ct);
        if (!await AuthorizedAsync(community, account, actor, ct)) return Outcome<int>.Fail(Failure.NotFound);
        var selected = input.Rows.OrderBy(r => r.Id).ToArray();
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { account, actor, input.CategoryId, selected }));
        var previous = await Context.Database.SqlQuery<byte[]>($"""
            SELECT request_hash AS "Value" FROM statement_group_reviews
            WHERE community={community} AND request_id={input.RequestId}
            """).SingleOrDefaultAsync(ct);
        var conflict = Outcome<int>.Fail(Failure.Conflict);
        if (previous is not null) return previous.SequenceEqual(hash) ? Outcome<int>.Success(selected.Length) : conflict;

        // Validate the entire selection before any insert, including repeated amounts on different dates.
        var ids = selected.Select(r => r.Id).ToArray();
        var candidates = await Candidates(community, account, actor).Where(r => ids.Contains(r.Id)).ToListAsync(ct);
        if (candidates.Count != ids.Length || candidates.Any(r => !r.CanGroup) ||
            candidates.DistinctBy(r => (r.Emitter, r.Description, r.Hint, r.Guidance)).Count() != 1)
            return conflict;
        var rows = await (from row in ReadOnlyQuery
            join b in Context.StatementBatches on new { row.CommunityId, Id = row.BatchId } equals new { b.CommunityId, b.Id }
            where row.CommunityId == community && b.AccountId == account && ids.Contains(row.Id) && b.CreatedAt <= at
            select row).ToDictionaryAsync(r => r.Id, ct);
        foreach (var choice in selected)
        {
            if (!rows.TryGetValue(choice.Id, out var row) || row.Version != choice.Version ||
                row.Status != "Pending" || !row.CanCreateExpense(false, false)) return conflict;
            var expense = row.CreateExpense(input.CategoryId, actor, at);
            if (await FinancialPersistence.InsertExpenseAsync(Context, expense, ct) != 1)
                return Outcome<int>.Fail(Failure.NotFound);
            row.Review("Created", expense.Id, actor, at, null);
            if (await StatementRepository.WriteReviewAsync(Context, row, actor, choice.Version, at, ct) != 1) return conflict;
        }
        var written = await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO statement_group_reviews(community,request_id,account,actor,category,rows,request_hash,recorded_at)
            SELECT {community},{input.RequestId},{account},{actor},{input.CategoryId},{ids},{hash},{at}
            WHERE comunitapp_can_administer({community},{actor})
            """, ct);
        if (written != 1) return conflict;
        await tx.CommitAsync(ct);
        return Outcome<int>.Success(selected.Length);
    }
}
