namespace ComunitApp.Domain.Communities;

public sealed class CommunityMembership
{
    private CommunityMembership() { }
    public CommunityMembership(Guid communityId, Guid userId, Guid personId, bool isAdministrator = false)
    {
        if (communityId == Guid.Empty || userId == Guid.Empty || personId == Guid.Empty) throw new DomainRuleException("membership.id.invalid");
        CommunityId = communityId;
        UserId = userId;
        PersonId = personId;
        IsAdministrator = isAdministrator;
    }
    public Guid CommunityId { get; private set; }
    public Guid UserId { get; private set; }
    public Guid PersonId { get; private set; }
    public bool IsEnabled { get; private set; } = true;
    public long Version { get; private set; } = 1;
    public bool IsAdministrator { get; private set; }
    public void ChangeAccess(bool enabled, bool administrator) { IsEnabled = enabled; IsAdministrator = administrator; }
    public void AssignAdministrator() => IsAdministrator = true;
    public void RevokeAdministrator() => IsAdministrator = false;
}
