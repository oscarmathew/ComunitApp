namespace ComunitApp.Domain.Communities;

public sealed class Community
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string TimeZoneId { get; init; }
}
