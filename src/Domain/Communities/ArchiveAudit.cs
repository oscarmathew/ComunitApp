namespace ComunitApp.Domain.Communities;

public sealed class ArchiveAudit
{
    public const string PropertyTarget = "Property";
    public const string PersonTarget = "Person";
    public const string ContactTarget = "Contact";
    public const string Archived = "Archived";
    public const string Restored = "Restored";

    private ArchiveAudit() { }

    public ArchiveAudit(Guid community, string targetKind, Guid target, long version, string action,
        Guid actor, DateTimeOffset at, string reason)
    {
        if (community == Guid.Empty || target == Guid.Empty || actor == Guid.Empty || version < 1 ||
            targetKind is not (PropertyTarget or PersonTarget or ContactTarget) || action is not (Archived or Restored) ||
            at == default || at.Offset != TimeSpan.Zero || !ValidReason(reason))
            throw new DomainRuleException("archive.audit.invalid");
        Id = Guid.NewGuid(); CommunityId = community; TargetKind = targetKind; TargetId = target;
        Version = version; Action = action; ActorUserId = actor; At = at; Reason = reason.Trim();
    }

    public static bool ValidReason(string? reason) =>
        !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= 1000;

    public Guid CommunityId { get; private set; }
    public Guid Id { get; private set; }
    public string TargetKind { get; private set; } = "";
    public Guid TargetId { get; private set; }
    public long Version { get; private set; }
    public string Action { get; private set; } = "";
    public Guid ActorUserId { get; private set; }
    public DateTimeOffset At { get; private set; }
    public string Reason { get; private set; } = "";
}
