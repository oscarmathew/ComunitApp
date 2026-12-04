namespace ComunitApp.Domain.Communities;

public sealed class Community
{
    public required Guid Id { get; init; }
    public required string Name { get; set; }
    public required string TimeZoneId { get; set; }
}
