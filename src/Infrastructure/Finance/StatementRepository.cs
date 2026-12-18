using ComunitApp.Application.Common;
using ComunitApp.Application.Finance;
using ComunitApp.Domain.Banking;
using ComunitApp.Domain.Expenses;
using ComunitApp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
namespace ComunitApp.Infrastructure.Finance;
public sealed class StatementRepository(CommunityDbContext db) : BaseRepository<StatementBatch>(db), IStatementRepository
{
    private IQueryable<Guid> ReturnedRows(Guid community) => Context.Database.SqlQuery<Guid>($"""
        SELECT debit AS "Value" FROM current_returns WHERE community={community}
        """);

    private IQueryable<Guid> PaidRows(Guid community, bool complete) => Context.Database.SqlQuery<Guid>($"""
        SELECT source_row AS "Value" FROM credit_totals WHERE community={community} AND complete={complete}
        """);

    // A batch can only be deleted while nothing was decided or recorded against any of its rows.
    private IQueryable<Guid> DeletableBatches(Guid community) => Context.Database.SqlQuery<Guid>($"""
        SELECT b."Id" AS "Value" FROM "StatementBatches" b
        WHERE b."CommunityId"={community} AND NOT EXISTS (
            SELECT 1 FROM "StatementRows" s WHERE s."CommunityId"=b."CommunityId" AND s."BatchId"=b."Id" AND (
                s."Status"<>'Pending' OR s."ExpenseId" IS NOT NULL
                OR EXISTS (SELECT 1 FROM other_incomes p WHERE p.community=s."CommunityId" AND p.source_row=s."Id")
                OR EXISTS (SELECT 1 FROM supplier_credits p WHERE p.community=s."CommunityId" AND p.source_row=s."Id")
                OR EXISTS (SELECT 1 FROM payment_allocations p WHERE p.community=s."CommunityId" AND p.source_row=s."Id")
                OR EXISTS (SELECT 1 FROM bank_returns r WHERE r.community=s."CommunityId" AND r.debit=s."Id")
                OR EXISTS (SELECT 1 FROM expense_payments e WHERE e.community=s."CommunityId" AND e.debit=s."Id")
                OR EXISTS (SELECT 1 FROM statement_category_rules c WHERE c.community=s."CommunityId" AND c.source_row=s."Id")
                OR EXISTS (SELECT 1 FROM statement_group_reviews g WHERE g.community=s."CommunityId" AND s."Id"=ANY(g.rows))))
        """);

    private IQueryable<StatementBatch> Authorized(Guid community,Guid user)=>ReadOnlyQuery.Where(b=>b.CommunityId==community&&Context.CanAdminister(community, user));
    private IQueryable<BatchDetails> Details(Guid community, Guid user, Guid? id = null, PageQuery? page = null)
    {
        var query = Authorized(community,user);
        var settled = FinancialPersistence.SettledDebits(Context, community, true);
        var partPaid = FinancialPersistence.SettledDebits(Context, community, false);
        var returned = ReturnedRows(community);
        var paid = PaidRows(community, true);
        var deletable = DeletableBatches(community);
        if(id.HasValue)query=query.Where(b=>b.Id==id.Value);
        if(page is not null)query=query.OrderByDescending(b=>b.CreatedAt).ThenBy(b=>b.Id).Skip(page.Offset).Take(page.Limit);
        return from b in query join a in Context.BankAccounts.AsNoTracking() on new{b.CommunityId,Id=b.AccountId} equals new{a.CommunityId,a.Id}
            select new BatchDetails(b.Id,b.AccountId,a.Name,b.CreatedAt,Context.StatementRows.Count(r=>r.CommunityId==community&&r.BatchId==b.Id),
                Context.StatementRows.Count(r=>r.CommunityId==community&&r.BatchId==b.Id&&((r.Status=="Pending"&&!paid.Contains(r.Id)&&!returned.Contains(r.Id)&&!settled.Contains(r.Id))||partPaid.Contains(r.Id))),Context.StatementRows.Count(r=>r.CommunityId==community&&r.BatchId==b.Id&&r.ErrorCodes!=""),deletable.Contains(b.Id));
    }
    public async Task<IReadOnlyList<BatchDetails>> ListAsync(Guid community,Guid user,PageQuery page,CancellationToken ct)=>await Details(community,user,page:page).ToListAsync(ct);
    public Task<BatchDetails?> GetAsync(Guid community,Guid batch,Guid user,CancellationToken ct)=>Details(community,user,batch).SingleOrDefaultAsync(ct);
    public async Task<FinancialWrite<UploadResult>> StoreAsync(StatementBatch batch,IReadOnlyList<StatementImportRow> rows,CancellationToken ct)
    {
        if(rows.Count is <1 or >10000||rows.Any(r=>r.CommunityId!=batch.CommunityId||r.BatchId!=batch.Id))throw new ArgumentException("Invalid statement rows.");
        await using var tx=await Context.Database.BeginTransactionAsync(ct);await FinancialPersistence.LockAsync(Context,batch.CommunityId,ct);
        if(!await Context.BankAccounts.AnyAsync(a=>a.CommunityId==batch.CommunityId&&a.Id==batch.AccountId&&Context.CanAdminister(batch.CommunityId, batch.CreatedByUserId),ct))return new(FinancialWriteStatus.NotFound);
        var old=await Authorized(batch.CommunityId,batch.CreatedByUserId).SingleOrDefaultAsync(b=>b.AccountId==batch.AccountId&&b.FileHash==batch.FileHash&&b.MappingHash==batch.MappingHash,ct);
        if(old is not null)return new(FinancialWriteStatus.Existing,new(old.Id,true));
        var inserted=await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "StatementBatches" ("CommunityId","AccountId","Id","FileHash","MappingHash","CreatedByUserId","CreatedAt")
            SELECT {batch.CommunityId},{batch.AccountId},{batch.Id},{batch.FileHash},{batch.MappingHash},{batch.CreatedByUserId},{batch.CreatedAt}
            WHERE comunitapp_can_administer({batch.CommunityId}, {batch.CreatedByUserId})
            """,ct);
        if(inserted==0)return new(FinancialWriteStatus.NotFound);
        Context.StatementRows.AddRange(rows);await Context.SaveChangesAsync(ct);await tx.CommitAsync(ct);return new(FinancialWriteStatus.Written,new(batch.Id,false));
    }
    private IQueryable<StatementImportRow> AuthorizedRows(Guid community,Guid batch,Guid user)=>Context.StatementRows.AsNoTracking().Where(r=>r.CommunityId==community&&r.BatchId==batch&&Authorized(community,user).Any(b=>b.Id==batch));
    public async Task<IReadOnlyList<RowReview>> RowsAsync(Guid community,Guid batch,Guid user,PageQuery page,CancellationToken ct)
    {
        var account=await Authorized(community,user).Where(b=>b.Id==batch).Select(b=>b.AccountId).SingleOrDefaultAsync(ct);
        var settled = FinancialPersistence.SettledDebits(Context, community, true);
        var partPaid = FinancialPersistence.SettledDebits(Context, community, false);
        var returned = ReturnedRows(community);
        var paid = PaidRows(community,true);
        var partial = PaidRows(community,false);
        var rows=await AuthorizedRows(community,batch,user).OrderBy(r=>r.RowNumber).Skip(page.Offset).Take(page.Limit)
            .Select(r=>new { Row=r, Settled=settled.Contains(r.Id), PartPaid=partPaid.Contains(r.Id), Returned=returned.Contains(r.Id), Paid=paid.Contains(r.Id), Partial=partial.Contains(r.Id), Similar=Context.StatementRows.Any(o=>o.CommunityId==community&&o.Id!=r.Id&&o.ErrorCodes==""&&o.Date==r.Date&&o.SignedAmount==r.SignedAmount&&o.Description==r.Description&&o.Reference==r.Reference&&
                Context.StatementBatches.Any(b=>b.CommunityId==community&&b.Id==o.BatchId&&b.AccountId==account)) }).ToListAsync(ct);
        var amounts=rows.Where(r=>r.Row.ErrorCodes.Length==0).Select(r=>EuroMoney.TryParse(r.Row.SignedAmount,out var value,true)&&value<0?-value:0).Where(v=>v>0).Distinct().ToArray();
        var found=await FinancialPersistence.Expenses(Context,community,user).Where(e=>amounts.Contains(e.Amount)).Select(e=>e.Amount).Distinct().ToListAsync(ct);
        return rows.Select(item=>{
            var r=item.Row;var match=r.ErrorCodes.Length==0&&EuroMoney.TryParse(r.SignedAmount,out var signed,true)&&(item.Similar || (signed < 0 && found.Contains(-signed)));
            return new RowReview(r.Id,r.RowNumber,r.Date,r.ValueDate,r.Description,r.SignedAmount,r.Reference,r.ErrorCodes.Length==0?[]:r.ErrorCodes.Split(';'),item.Settled ? "Paid" : item.PartPaid ? "PartPaid" : item.Returned ? "Returned" : item.Paid ? "Collected" : item.Partial ? "Partial" : r.Status,r.ExpenseId,r.Version,r.ReviewNote,[],[],false,match,Emitter:r.Emitter, CanMatchReceipts:r.PendingCredit() is not null);
        }).ToArray();
    }

    public async Task<RowReview?> RowAsync(Guid community,Guid batch,Guid row,Guid user,CancellationToken ct)
    {
        var record=await AuthorizedRows(community,batch,user).SingleOrDefaultAsync(r=>r.Id==row,ct);return record is null?null:await ReviewDetailsAsync(record,user,ct);
    }
    private async Task<StatementCategorySuggestion?> SuggestCategoryAsync(StatementImportRow row, Guid user, CancellationToken ct)
    {
        var community = row.CommunityId;
        var byEmitter = row.Emitter is not null;
        var key = row.Emitter ?? row.Description;
        var suggestions = await Context.Database.SqlQuery<StatementCategorySuggestion>($"""
            WITH preferred AS (
                SELECT category FROM statement_category_rules
                WHERE community={community} AND by_emitter={byEmitter} AND concept_key=comunitapp_statement_concept_key({key})
                    AND comunitapp_can_administer({community},{user})
                ORDER BY sequence DESC LIMIT 1
            ), history AS (
                SELECT DISTINCT e."CategoryId" AS category FROM "StatementRows" s
                JOIN classified_expenses e ON e."CommunityId"=s."CommunityId" AND e."Id"=s."ExpenseId"
                WHERE s."CommunityId"={community} AND s."Status" IN ('Created','Linked')
                    AND (s."Emitter" IS NOT NULL)={byEmitter}
                    AND comunitapp_statement_concept_key(COALESCE(s."Emitter",s."Description"))=comunitapp_statement_concept_key({key})
                    AND comunitapp_can_administer({community},{user}) AND NOT EXISTS (SELECT 1 FROM preferred)
                LIMIT 2
            )
            SELECT c."Id" AS "Id", c."Name" AS "Name", matches.source AS "Source"
            FROM (SELECT category, 'Rule' AS source FROM preferred UNION ALL SELECT category, 'History' FROM history) matches
            JOIN "ExpenseCategories" c ON c."CommunityId"={community} AND c."Id"=matches.category
            """).ToListAsync(ct);
        return suggestions.Count == 1 ? suggestions[0] : null;
    }

    private Task<int> RememberCategoryAsync(Guid community, Guid row, Guid category, Guid user, DateTimeOffset at, CancellationToken ct) =>
        Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO statement_category_rules (community,source_row,by_emitter,concept_key,category,actor,recorded_at)
            SELECT s."CommunityId", s."Id", s."Emitter" IS NOT NULL,
                comunitapp_statement_concept_key(COALESCE(s."Emitter",s."Description")), e."CategoryId", {user}, {at}
            FROM "StatementRows" s JOIN "Expenses" e ON e."CommunityId"=s."CommunityId" AND e."Id"=s."ExpenseId"
            WHERE s."CommunityId"={community} AND s."Id"={row} AND s."Status"='Created' AND e."CategoryId"={category}
                AND comunitapp_can_administer({community},{user})
            """, ct);

    private async Task<RowReview> ReviewDetailsAsync(StatementImportRow row,Guid user,CancellationToken ct)
    {
        var candidates=Array.Empty<ExpenseDetails>();var similar=Array.Empty<SimilarStatement>();var more=false;
        if(row.ErrorCodes.Length==0&&EuroMoney.TryParse(row.SignedAmount,out var amount,true)&&amount<0)
        {
            var expenses=FinancialPersistence.Expenses(Context,row.CommunityId,user).Where(e=>e.Amount == -amount)
                .OrderByDescending(e=>e.Date==row.Date).ThenByDescending(e=>e.Date).ThenBy(e=>e.Id).Take(11);
            var found=await FinancialPersistence.DetailsAsync(Context,expenses,ct);candidates=found.Take(10).ToArray();more=found.Count>10;
        }
        if (row.CanIncorporateExpense || row.PendingCredit() is not null)
        {
            var account=await Authorized(row.CommunityId,user).Where(b=>b.Id==row.BatchId).Select(b=>b.AccountId).SingleOrDefaultAsync(ct);
            similar=await (from other in Context.StatementRows.AsNoTracking()
                join b in Authorized(row.CommunityId,user) on new{other.CommunityId,Id=other.BatchId} equals new{b.CommunityId,b.Id}
                where other.Id!=row.Id&&b.AccountId==account&&other.ErrorCodes==""&&other.Date==row.Date&&other.SignedAmount==row.SignedAmount&&other.Description==row.Description&&other.Reference==row.Reference
                orderby b.CreatedAt,other.RowNumber
                select new SimilarStatement(other.BatchId,other.Id,other.Status,other.ExpenseId)).Take(11).ToArrayAsync(ct);
        }
        var suggestion = row.Status == "Pending" && row.CanIncorporateExpense
            ? await SuggestCategoryAsync(row, user, ct) : null;
        var status = row.Status;
        if (row.CanIncorporateExpense)
        {
            if (await ReturnedRows(row.CommunityId).ContainsAsync(row.Id, ct)) status = "Returned";
            else if (await FinancialPersistence.SettledDebits(Context, row.CommunityId, true).ContainsAsync(row.Id, ct)) status = "Paid";
            else if (await FinancialPersistence.SettledDebits(Context, row.CommunityId, false).ContainsAsync(row.Id, ct)) status = "PartPaid";
        }
        if (row.PendingCredit() is not null)
        {
            if (await PaidRows(row.CommunityId, complete:true).ContainsAsync(row.Id, ct)) status = "Collected";
            else if (await PaidRows(row.CommunityId, false).ContainsAsync(row.Id, ct)) status = "Partial";
        }
        return new(row.Id,row.RowNumber,row.Date,row.ValueDate,row.Description,row.SignedAmount,row.Reference,
            row.ErrorCodes.Length==0?[]:row.ErrorCodes.Split(';'),status,row.ExpenseId,row.Version,row.ReviewNote,candidates,similar.Take(10).ToArray(),more||similar.Length>10,candidates.Length>0||similar.Length>0,suggestion,row.Emitter,row.PendingCredit() is not null);
    }
    public async Task<FinancialWrite<RowReview>> ReviewAsync(Guid community,Guid batch,Guid rowId,Guid user,ReviewInput input,DateTimeOffset at,CancellationToken ct)
    {
        if(input.Action is not ("Create" or "Link" or "Ignore")||input.Version<1||input.Note?.Trim().Length>1000||
            (input.RememberCategory && input.Action != "Create"))return new(FinancialWriteStatus.Conflict);
        await using var tx=await Context.Database.BeginTransactionAsync(ct);await FinancialPersistence.LockAsync(Context,community,ct);
        var row=await Context.StatementRows.AsNoTracking().SingleOrDefaultAsync(r=>r.CommunityId==community&&r.BatchId==batch&&r.Id==rowId&&Authorized(community,user).Any(b=>b.Id==batch),ct);
        if(row is null)return new(FinancialWriteStatus.NotFound);
        if (await ReturnedRows(community).ContainsAsync(rowId, ct)) return new(FinancialWriteStatus.Conflict);
        if (await Context.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT 1 FROM credit_totals WHERE community={community} AND source_row={rowId}) AS "Value"
            """).SingleAsync(ct)) return new(FinancialWriteStatus.Conflict);
        var note=string.IsNullOrWhiteSpace(input.Note)?null:input.Note.Trim();
        if(row.Status!="Pending")
        {
            var expected=input.Action switch{"Create"=>"Created","Link"=>"Linked","Ignore"=>"Ignored",_=>""};
            var same=row.Status==expected&&row.ReviewNote==note&&(input.Action!="Link"||row.ExpenseId==input.ExpenseId);
            if (same && input.Action == "Create")
            {
                var remembered = await Context.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM statement_category_rules WHERE community={community} AND source_row={row.Id})
                    AS "Value"
                    """).SingleAsync(ct);
                same = remembered == input.RememberCategory &&
                    await Context.Expenses.AnyAsync(e => e.CommunityId == community && e.Id == row.ExpenseId &&
                        e.CategoryId == input.CategoryId, ct);
            }
            return same?new(FinancialWriteStatus.Existing,await ReviewDetailsAsync(row,user,ct)):new(FinancialWriteStatus.Conflict);
        }
        if (await FinancialPersistence.SettledDebits(Context, community).ContainsAsync(rowId, ct))
            return new(FinancialWriteStatus.Conflict);
        var createdAt=await Authorized(community,user).Where(b=>b.Id==batch).Select(b=>b.CreatedAt).SingleAsync(ct);
        if(row.Version!=input.Version||at<createdAt)return new(FinancialWriteStatus.Conflict);
        Guid? expenseId=null;
        if(input.Action!="Ignore")
        {
            if(!row.CanIncorporateExpense)return new(FinancialWriteStatus.Conflict);
            if(input.Action=="Create")
            {
                var details=await ReviewDetailsAsync(row,user,ct);
                if(!row.CanCreateExpense(details.PossibleMatch,input.AcknowledgePossibleDuplicate))return new(FinancialWriteStatus.Conflict);
                var expense=row.CreateExpense(input.CategoryId!.Value,user,at);
                if(await FinancialPersistence.InsertExpenseAsync(Context,expense,ct)==0)return new(FinancialWriteStatus.NotFound);
                expenseId=expense.Id;
            }
            else {
                if(!await FinancialPersistence.Expenses(Context,community,user).AnyAsync(e=>e.Id==input.ExpenseId,ct))return new(FinancialWriteStatus.NotFound);
                expenseId=input.ExpenseId;
            }
        }
        row.Review(input.Action switch{"Create"=>"Created","Link"=>"Linked",_=>"Ignored"},expenseId,user,at,note);
        // Recheck authorisation in the write itself; the surrounding transaction also covers the expense insert.
        var written = await WriteReviewAsync(Context, row, user, input.Version, at, ct);
        if(written==0)return new(FinancialWriteStatus.Conflict);
        if (input.RememberCategory &&
            await RememberCategoryAsync(community, row.Id, input.CategoryId!.Value, user, at, ct) != 1)
            return new(FinancialWriteStatus.Conflict);
        await tx.CommitAsync(ct);return new(FinancialWriteStatus.Written,await ReviewDetailsAsync(row,user,ct));
    }

    public async Task<FinancialWrite<DeletedBatch>> DeleteAsync(Guid community,Guid batch,Guid user,DateTimeOffset at,CancellationToken ct)
    {
        await using var tx=await Context.Database.BeginTransactionAsync(ct);await FinancialPersistence.LockAsync(Context,community,ct);
        var found=await Authorized(community,user).Where(b=>b.Id==batch).Select(b=>new{b.AccountId,b.FileHash,b.CreatedAt,b.CreatedByUserId}).SingleOrDefaultAsync(ct);
        if(found is null)return new(FinancialWriteStatus.NotFound);
        if(!await DeletableBatches(community).ContainsAsync(batch,ct))return new(FinancialWriteStatus.Conflict);
        var count=await Context.StatementRows.CountAsync(r=>r.CommunityId==community&&r.BatchId==batch,ct);
        var recorded=await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO statement_batch_deletions (community,batch,account,file_hash,row_count,imported_by,imported_at,deleted_by,deleted_at)
            SELECT {community},{batch},{found.AccountId},{found.FileHash},{count},{found.CreatedByUserId},{found.CreatedAt},{user},{at}
            WHERE {count}>0 AND comunitapp_can_administer({community},{user})
            """,ct);
        if(recorded==0)return new(FinancialWriteStatus.Conflict);
        await Context.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM statement_review_hints h USING "StatementRows" s
            WHERE s."CommunityId"={community} AND s."BatchId"={batch} AND h.community=s."CommunityId" AND h.source_row=s."Id"
            """,ct);
        var rows=await Context.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM "StatementRows" WHERE "CommunityId"={community} AND "BatchId"={batch} AND "Status"='Pending'
            """,ct);
        var batches=await Context.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM "StatementBatches" WHERE "CommunityId"={community} AND "Id"={batch}
            """,ct);
        if(rows!=count||batches!=1)return new(FinancialWriteStatus.Conflict);
        await tx.CommitAsync(ct);return new(FinancialWriteStatus.Written,new(batch,count));
    }

    internal static Task<int> WriteReviewAsync(CommunityDbContext db, StatementImportRow row, Guid user,
        long version, DateTimeOffset at, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "StatementRows" SET "Status"={row.Status},"ExpenseId"={row.ExpenseId},"Version"={row.Version},"ReviewedByUserId"={user},"ReviewedAt"={at},"ReviewNote"={row.ReviewNote}
            WHERE "CommunityId"={row.CommunityId} AND "Id"={row.Id} AND "Version"={version} AND "Status"='Pending'
            AND comunitapp_can_administer({row.CommunityId}, {user})
            """,ct);
}
