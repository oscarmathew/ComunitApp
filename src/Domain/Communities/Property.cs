namespace ComunitApp.Domain.Communities;

public sealed class Property
{
    public required Guid CommunityId { get; init; }
    public required Guid Id { get; init; }
    public required string Name { get; set; }
    public required string Kind { get; set; }
}
