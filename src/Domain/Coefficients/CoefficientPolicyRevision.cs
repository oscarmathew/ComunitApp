using ComunitApp.Domain.Communities;

namespace ComunitApp.Domain.Coefficients;

public enum CoefficientModel { Percentage, RelativeWeight }

public sealed class CoefficientPolicyRevision
{
    private CoefficientPolicyRevision() { }

    public CoefficientPolicyRevision(Guid communityId, Guid id, long version, CoefficientModel model,
        string reason, Guid changedByUserId, DateTimeOffset effectiveFrom)
    {
        if (communityId == Guid.Empty || id == Guid.Empty || changedByUserId == Guid.Empty)
            throw new DomainRuleException("coefficient.policy.id.invalid");
        if (version < 1) throw new DomainRuleException("version.invalid");
        if (!Enum.IsDefined(model)) throw new DomainRuleException("coefficient.model.invalid");
        if (!ValidReason(reason)) throw new DomainRuleException("coefficient.reason.invalid");
        if (effectiveFrom == default || effectiveFrom.Offset != TimeSpan.Zero)
            throw new DomainRuleException("coefficient.effectiveFrom.invalid");
        CommunityId = communityId; Id = id; Version = version; Model = model;
        Reason = reason.Trim(); ChangedByUserId = changedByUserId; EffectiveFrom = effectiveFrom;
    }

    public Guid CommunityId { get; private set; }
    public Guid Id { get; private set; }
    public long Version { get; private set; }
    public CoefficientModel Model { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public Guid ChangedByUserId { get; private set; }
    public DateTimeOffset EffectiveFrom { get; private set; }

    public static bool ValidModel(string? value) => value is nameof(CoefficientModel.Percentage) or nameof(CoefficientModel.RelativeWeight);
    public static bool ValidReason(string? reason) => !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= 1000;
}
