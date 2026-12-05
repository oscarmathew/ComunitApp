namespace ComunitApp.Domain.Communities;

public sealed class Community
{
    private Community() { }
    public Community(Guid id, string name, string timeZoneId)
    {
        if (id == Guid.Empty) throw new DomainRuleException("community.id.invalid");
        Id = id;
        Rename(name, timeZoneId);
    }
    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string TimeZoneId { get; private set; } = string.Empty;
    public long Version { get; private set; } = 1;

    public static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= 200;
    public static bool ValidTimeZone(string? zone) => !string.IsNullOrWhiteSpace(zone) &&
        zone.Length <= 100 && TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _);
    public void Rename(string name, string timeZoneId)
    {
        if (!ValidName(name)) throw new DomainRuleException("community.name.invalid");
        if (!ValidTimeZone(timeZoneId)) throw new DomainRuleException("community.timeZone.invalid");
        Name = name.Trim();
        TimeZoneId = timeZoneId;
    }
}
