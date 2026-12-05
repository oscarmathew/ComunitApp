namespace ComunitApp.Domain.Communities;

public sealed class CommunityInvitation
{
    public required Guid Id { get; init; }
    public required Guid CommunityId { get; init; }
    public required Guid IssuedByUserId { get; init; }
    public required string Email { get; init; }
    public required string TokenHash { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? AcceptedAt { get; set; }

    public bool CanBeAcceptedAt(DateTimeOffset now) => AcceptedAt is null && ExpiresAt > now;
}
