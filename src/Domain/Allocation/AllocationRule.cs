using ComunitApp.Domain.Communities;

namespace ComunitApp.Domain.Allocation;

public enum AllocationMethod { Coefficient, Equal }

public sealed class AllocationRule
{
    public const int MaximumParticipants = 2000;
    private AllocationRule() { }
    public AllocationRule(Guid communityId, Guid id, string name)
    {
        if (communityId == Guid.Empty || id == Guid.Empty) throw new DomainRuleException("allocation.id.invalid");
        if (!ValidName(name)) throw new DomainRuleException("allocation.name.invalid");
        CommunityId = communityId; Id = id; Name = name.Trim(); NormalizedName = NormalizeName(name);
    }
    public Guid CommunityId { get; private set; }
    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string NormalizedName { get; private set; } = string.Empty;
    public long Version { get; private set; } = 1;
    public static bool ValidName(string? value) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= 100;
    public static string NormalizeName(string value) => value.Trim().ToUpperInvariant();
    public static bool ValidReason(string? reason) => !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= 1000;
}

public sealed class AllocationRuleRevision
{
    private readonly List<AllocationRuleParticipant> _participants = [];
    private AllocationRuleRevision() { }
    public AllocationRuleRevision(Guid communityId, Guid ruleId, Guid id, long version, string name, AllocationMethod method,
        Guid? expenseCategoryId, IReadOnlyCollection<Guid> participantPropertyIds, string reason, Guid changedByUserId, DateTimeOffset effectiveFrom)
    {
        if (communityId == Guid.Empty || ruleId == Guid.Empty || id == Guid.Empty || changedByUserId == Guid.Empty || expenseCategoryId == Guid.Empty)
            throw new DomainRuleException("allocation.id.invalid");
        if (version < 1) throw new DomainRuleException("version.invalid");
        if (!AllocationRule.ValidName(name)) throw new DomainRuleException("allocation.name.invalid");
        if (!Enum.IsDefined(method)) throw new DomainRuleException("allocation.method.invalid");
        if (participantPropertyIds is null || participantPropertyIds.Count == 0 || participantPropertyIds.Count > AllocationRule.MaximumParticipants ||
            participantPropertyIds.Any(item => item == Guid.Empty) || participantPropertyIds.Distinct().Count() != participantPropertyIds.Count)
            throw new DomainRuleException("allocation.participants.invalid");
        if (!AllocationRule.ValidReason(reason)) throw new DomainRuleException("allocation.reason.invalid");
        if (effectiveFrom == default || effectiveFrom.Offset != TimeSpan.Zero) throw new DomainRuleException("allocation.effectiveFrom.invalid");
        CommunityId = communityId; RuleId = ruleId; Id = id; Version = version; Name = name.Trim(); Method = method;
        ExpenseCategoryId = expenseCategoryId; Reason = reason.Trim(); ChangedByUserId = changedByUserId; EffectiveFrom = effectiveFrom;
        _participants.AddRange(participantPropertyIds.Select(propertyId => new AllocationRuleParticipant(communityId, id, propertyId)));
    }
    public Guid CommunityId { get; private set; }
    public Guid RuleId { get; private set; }
    public Guid Id { get; private set; }
    public long Version { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public AllocationMethod Method { get; private set; }
    public Guid? ExpenseCategoryId { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public Guid ChangedByUserId { get; private set; }
    public DateTimeOffset EffectiveFrom { get; private set; }
    public IReadOnlyList<AllocationRuleParticipant> Participants => _participants.AsReadOnly();
}

public sealed class AllocationRuleParticipant
{
    private AllocationRuleParticipant() { }
    public AllocationRuleParticipant(Guid communityId, Guid revisionId, Guid propertyId)
    {
        if (communityId == Guid.Empty || revisionId == Guid.Empty || propertyId == Guid.Empty)
            throw new DomainRuleException("allocation.id.invalid");
        CommunityId = communityId; RevisionId = revisionId; PropertyId = propertyId;
    }
    public Guid CommunityId { get; private set; }
    public Guid RevisionId { get; private set; }
    public Guid PropertyId { get; private set; }
}
