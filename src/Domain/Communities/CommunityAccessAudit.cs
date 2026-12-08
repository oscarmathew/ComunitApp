namespace ComunitApp.Domain.Communities;

public sealed class CommunityAccessAudit
{
    private CommunityAccessAudit() { }
    public CommunityAccessAudit(Guid community, Guid person, Guid target, string targetKind, long version, string action,
        Guid? actor, string source, DateTimeOffset at, string reason, bool? enabled = null, bool? administrator = null)
    {
        if (community == Guid.Empty || person == Guid.Empty || target == Guid.Empty || version < 1 ||
            targetKind is not ("Membership" or "Invitation") || source is not ("Administrator" or "Invitation" or "LocalOperator" or "Migration") ||
            (source is "Administrator" or "Invitation" && (!actor.HasValue || actor == Guid.Empty)) || actor == Guid.Empty ||
            at == default || at.Offset != TimeSpan.Zero || string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000 ||
            action is not ("Invited" or "Accepted" or "InvitationRevoked" or "AccessChanged" or "Granted" or "LegacyLinked" or "LocalRoleAssigned"))
            throw new DomainRuleException("communityAccess.audit.invalid");
        Id = Guid.NewGuid(); CommunityId = community; PersonId = person; TargetId = target; TargetKind = targetKind;
        Version = version; Action = action; ActorUserId = actor; Source = source; At = at; Reason = reason.Trim(); Enabled = enabled; IsAdministrator = administrator;
    }
    public Guid Id { get; private set; }
    public Guid CommunityId { get; private set; }
    public Guid PersonId { get; private set; }
    public Guid TargetId { get; private set; }
    public string TargetKind { get; private set; } = "";
    public long Version { get; private set; }
    public string Action { get; private set; } = "";
    public Guid? ActorUserId { get; private set; }
    public string Source { get; private set; } = "";
    public DateTimeOffset At { get; private set; }
    public string Reason { get; private set; } = "";
    public bool? Enabled { get; private set; }
    public bool? IsAdministrator { get; private set; }
}
