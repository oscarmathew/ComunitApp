using System.Data;
using ComunitApp.Application.Allocation;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Communities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComunitApp.Infrastructure.Services;

public sealed class AllocationRuleRepository(CommunityDbContext db)
    : BaseRepository<AllocationRuleRevision>(db), IAllocationRuleRepository
{
    public async Task<IReadOnlyList<AllocationRuleSummary>?> ListAsAdministratorAsync(Guid communityId, Guid userId, PageQuery page, CancellationToken cancellationToken)
    {
        if (!await Context.Communities.AsNoTracking().AnyAsync(community => community.Id == communityId && Context.CanAdminister(communityId, userId), cancellationToken))
            return null;
        var query = (from rule in Context.AllocationRules.AsNoTracking()
            where rule.CommunityId == communityId && Context.CanAdminister(communityId, userId)
            let latest = ReadOnlyQuery.Where(item => item.CommunityId == communityId && item.RuleId == rule.Id).OrderByDescending(item => item.Version).First()
            select new { rule.Id, latest.Name, latest.Method, latest.ExpenseCategoryId, Count = latest.Participants.Count, latest.Version, latest.EffectiveFrom });
        if (!string.IsNullOrWhiteSpace(page.Search)) query = query.Where(row => row.Name.Contains(page.Search));
        var ordered = page.Descending ? query.OrderByDescending(row => row.Name) : query.OrderBy(row => row.Name);
        var rows = await ordered.ThenBy(row => row.Id).Skip(page.Offset).Take(page.Limit).ToListAsync(cancellationToken);
        return rows.Select(row => new AllocationRuleSummary(row.Id, row.Name, row.Method.ToString(), row.ExpenseCategoryId, row.Count, row.Version, row.EffectiveFrom)).ToList();
    }

    public async Task<AllocationRuleDetails?> GetAsAdministratorAsync(Guid communityId, Guid ruleId, Guid userId, CancellationToken cancellationToken)
    {
        var latest = await ReadOnlyQuery.Include(item => item.Participants)
            .Where(item => item.CommunityId == communityId && item.RuleId == ruleId && Context.CanAdminister(communityId, userId))
            .OrderByDescending(item => item.Version).FirstOrDefaultAsync(cancellationToken);
        return latest is null ? null : new(ruleId, latest.Name, latest.Method.ToString(), latest.ExpenseCategoryId,
            latest.Participants.Select(item => item.PropertyId).OrderBy(id => id).ToList(), latest.Version, latest.EffectiveFrom);
    }

    public async Task<IReadOnlyList<AllocationRuleHistory>> HistoryAsAdministratorAsync(Guid communityId, Guid ruleId, Guid userId, PageQuery page, CancellationToken cancellationToken)
    {
        var rows = await (from item in ReadOnlyQuery.Include(revision => revision.Participants)
            where item.CommunityId == communityId && item.RuleId == ruleId && Context.CanAdminister(communityId, userId)
            join actor in Context.Users on item.ChangedByUserId equals actor.Id
            orderby item.Version descending
            select new { Revision = item, Actor = actor.UserName })
            .Skip(page.Offset).Take(page.Limit).ToListAsync(cancellationToken);
        return rows.Select(row => new AllocationRuleHistory(row.Revision.Id, row.Revision.Version, row.Revision.Name, row.Revision.Method.ToString(),
            row.Revision.ExpenseCategoryId, row.Revision.Participants.Select(item => item.PropertyId).OrderBy(id => id).ToList(),
            row.Revision.Reason, row.Revision.ChangedByUserId, row.Actor, row.Revision.EffectiveFrom)).ToList();
    }

    public async Task<AllocationWriteStatus> AppendAsAdministratorAsync(AllocationRuleRevision revision, long expectedVersion, Guid userId, CancellationToken cancellationToken)
    {
        if (expectedVersion < 0 || expectedVersion == long.MaxValue || revision.Version != expectedVersion + 1 || revision.ChangedByUserId != userId)
            throw new ArgumentException("Invalid revision or actor.");
        var communityId = revision.CommunityId;
        await using var transaction = await Context.Database.BeginTransactionAsync(cancellationToken);
        var locked = await Context.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM "Communities" WHERE "Id" = {communityId}
            AND comunitapp_can_administer({communityId}, {userId})
            FOR UPDATE
            """).ToListAsync(cancellationToken);
        if (locked.Count == 0) return AllocationWriteStatus.NotFound;
        var propertyIds = revision.Participants.Select(item => item.PropertyId).ToList();
        var validProperties = await Context.Properties.AsNoTracking()
            .CountAsync(property => property.CommunityId == communityId && propertyIds.Contains(property.Id) && (!property.IsArchived || expectedVersion > 0 && Context.AllocationRuleRevisions.Any(previous =>
                previous.CommunityId == communityId && previous.RuleId == revision.RuleId && previous.Version == expectedVersion &&
                previous.Participants.Any(participant => participant.PropertyId == property.Id))), cancellationToken);
        var validCategory = revision.ExpenseCategoryId is null || await Context.ExpenseCategories.AsNoTracking()
            .AnyAsync(category => category.CommunityId == communityId && category.Id == revision.ExpenseCategoryId, cancellationToken);
        if (validProperties != propertyIds.Count || !validCategory) return AllocationWriteStatus.ReferencesInvalid;
        var normalized = AllocationRule.NormalizeName(revision.Name);
        if (await Context.AllocationRules.AsNoTracking().AnyAsync(rule => rule.CommunityId == communityId && rule.NormalizedName == normalized && rule.Id != revision.RuleId, cancellationToken))
            return AllocationWriteStatus.NameInUse;
        try
        {
            if (expectedVersion == 0)
            {
                var inserted = await Context.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO "AllocationRules" ("CommunityId", "Id", "Name", "NormalizedName", "Version")
                    SELECT {communityId}, {revision.RuleId}, {revision.Name}, {normalized}, 1
                    WHERE comunitapp_can_administer({communityId}, {userId})
                    """, cancellationToken);
                if (inserted == 0) return AllocationWriteStatus.NotFound;
            }
            else
            {
                var updated = await Context.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE "AllocationRules" SET "Name" = {revision.Name}, "NormalizedName" = {normalized}, "Version" = {revision.Version}
                    WHERE "CommunityId" = {communityId} AND "Id" = {revision.RuleId} AND "Version" = {expectedVersion}
                    AND comunitapp_can_administer({communityId}, {userId})
                    """, cancellationToken);
                if (updated == 0)
                    return await Context.AllocationRules.AsNoTracking().AnyAsync(rule => rule.CommunityId == communityId && rule.Id == revision.RuleId && Context.CanAdminister(communityId, userId), cancellationToken)
                        ? AllocationWriteStatus.Conflict : AllocationWriteStatus.NotFound;
            }
            var insertedRevision = await Context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "AllocationRuleRevisions"
                    ("CommunityId", "Id", "RuleId", "Version", "Name", "Method", "ExpenseCategoryId", "Reason", "ChangedByUserId", "EffectiveFrom")
                SELECT {communityId}, {revision.Id}, {revision.RuleId}, {revision.Version}, {revision.Name}, {revision.Method.ToString()},
                    {revision.ExpenseCategoryId}, {revision.Reason}, {userId}, {revision.EffectiveFrom}
                WHERE comunitapp_can_administer({communityId}, {userId}) AND EXISTS (
                    SELECT 1 FROM "AllocationRules" WHERE "CommunityId"={communityId} AND "Id"={revision.RuleId} AND "Version"={revision.Version})
                """, cancellationToken);
            if (insertedRevision == 0) return AllocationWriteStatus.NotFound;
            await Context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "AllocationRuleParticipants" ("CommunityId", "RevisionId", "PropertyId")
                SELECT {communityId}, {revision.Id}, property_id FROM unnest({propertyIds.ToArray()}) AS property_id
                """, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return AllocationWriteStatus.Updated;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            Context.ChangeTracker.Clear();
            return exception.ConstraintName == "IX_AllocationRules_CommunityId_NormalizedName" ? AllocationWriteStatus.NameInUse : AllocationWriteStatus.Conflict;
        }
    }

    public async Task<AllocationPreviewData?> PreviewDataAsAdministratorAsync(Guid communityId, Guid ruleId, DateTimeOffset at, Guid userId, CancellationToken cancellationToken)
    {
        await using var snapshot = Context.Database.CurrentTransaction is null
            ? await Context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken)
            : null;
        var rule = await GetAsAdministratorAsync(communityId, ruleId, userId, cancellationToken);
        if (rule is null) return null;
        var ids = rule.PropertyIds.ToList();
        var properties = await Context.Properties.AsNoTracking().Where(property => property.CommunityId == communityId && ids.Contains(property.Id))
            .Select(property => new { property.Id, property.Name }).ToListAsync(cancellationToken);
        var audits = await Context.ArchiveAudits.AsNoTracking()
            .Where(audit => audit.CommunityId == communityId && audit.TargetKind == ArchiveAudit.PropertyTarget && ids.Contains(audit.TargetId) && audit.At <= at)
            .Select(audit => new { audit.TargetId, audit.Action, audit.At, audit.Version }).ToListAsync(cancellationToken);
        var policyId = await Context.CoefficientPolicyRevisions.AsNoTracking().Where(policy => policy.CommunityId == communityId)
            .OrderByDescending(policy => policy.Version).Select(policy => (Guid?)policy.Id).FirstOrDefaultAsync(cancellationToken);
        var coefficients = await Context.PropertyCoefficientRevisions.AsNoTracking()
            .Where(item => item.CommunityId == communityId && ids.Contains(item.PropertyId))
            .GroupBy(item => item.PropertyId)
            .Select(group => group.OrderByDescending(item => item.Version).Select(item => new { item.PropertyId, item.PolicyRevisionId, item.Value }).First())
            .ToListAsync(cancellationToken);
        var method = Enum.Parse<AllocationMethod>(rule.Method);
        return new(method, properties.OrderBy(property => property.Name, StringComparer.Ordinal).ThenBy(property => property.Id).Select(property =>
        {
            var archived = AllocationCalculator.IsArchivedAt(audits.Where(audit => audit.TargetId == property.Id).Select(audit => (audit.Action, audit.At, audit.Version)), at);
            var coefficient = coefficients.FirstOrDefault(item => item.PropertyId == property.Id);
            return new AllocationPreviewParticipant(property.Id, property.Name, archived,
                policyId.HasValue && coefficient is not null && coefficient.PolicyRevisionId == policyId ? coefficient.Value : null);
        }).ToList(), rule.Version, rule.Name);
    }
}
