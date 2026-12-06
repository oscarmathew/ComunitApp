using ComunitApp.Domain.Communities;
using ComunitApp.Domain.People;

namespace ComunitApp.Domain.Ownerships;

public sealed class OwnershipCorrection
{
    private OwnershipCorrection() { }

    public OwnershipCorrection(Guid communityId, Guid id, Guid propertyId, Guid originalOwnershipId,
        Guid replacementOwnershipId, long originalVersion, string reason, Guid correctedByUserId, DateTimeOffset correctedAt,
        string originalPersonName, string replacementPersonName, DateOnly? replacementValidTo)
    {
        if (new[] { communityId, id, propertyId, originalOwnershipId, replacementOwnershipId, correctedByUserId }.Any(value => value == Guid.Empty) ||
            originalOwnershipId == replacementOwnershipId) throw new DomainRuleException("ownership.correction.id.invalid");
        if (originalVersion < 1 || originalVersion == long.MaxValue) throw new DomainRuleException("version.invalid");
        if (!ValidReason(reason)) throw new DomainRuleException("ownership.correction.reason.invalid");
        if (correctedAt.Offset != TimeSpan.Zero) throw new DomainRuleException("ownership.audit.invalid");
        if (!Person.ValidName(originalPersonName) || !Person.ValidName(replacementPersonName))
            throw new DomainRuleException("person.name.invalid");
        OriginalPersonName = originalPersonName; ReplacementPersonName = replacementPersonName;
        ReplacementValidTo = replacementValidTo;
        CommunityId = communityId; Id = id; PropertyId = propertyId;
        OriginalOwnershipId = originalOwnershipId; ReplacementOwnershipId = replacementOwnershipId;
        OriginalVersion = originalVersion; Reason = reason.Trim();
        CorrectedByUserId = correctedByUserId; CorrectedAt = correctedAt;
    }

    public string OriginalPersonName { get; private set; } = string.Empty;
    public string ReplacementPersonName { get; private set; } = string.Empty;
    public DateOnly? ReplacementValidTo { get; private set; }
    public Guid CommunityId { get; private set; }
    public Guid Id { get; private set; }
    public Guid PropertyId { get; private set; }
    public Guid OriginalOwnershipId { get; private set; }
    public Guid ReplacementOwnershipId { get; private set; }
    public long OriginalVersion { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public Guid CorrectedByUserId { get; private set; }
    public DateTimeOffset CorrectedAt { get; private set; }

    public static bool ValidReason(string? reason) => !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= 1000;
}
