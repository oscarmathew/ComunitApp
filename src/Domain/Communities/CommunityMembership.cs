namespace ComunitApp.Domain.Communities;

public sealed class CommunityMembership
{
    private CommunityMembership() { }
    public CommunityMembership(Guid communityId, Guid userId, bool isAdministrator = false)
    {
        if (communityId == Guid.Empty || userId == Guid.Empty) throw new DomainRuleException("membership.id.invalid");
        CommunityId = communityId;
        UserId = userId;
        IsAdministrator = isAdministrator;
    }
    public Guid CommunityId { get; private set; }
    public Guid UserId { get; private set; }
    public bool IsAdministrator { get; private set; }
    public void AssignAdministrator() => IsAdministrator = true;
    public void RevokeAdministrator() => IsAdministrator = false;
}
