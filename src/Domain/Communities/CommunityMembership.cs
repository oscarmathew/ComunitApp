namespace ComunitApp.Domain.Communities;

public sealed class CommunityMembership
{
    public required Guid CommunityId { get; init; }
    public required Guid UserId { get; init; }
    public bool IsAdministrator { get; set; }
}
