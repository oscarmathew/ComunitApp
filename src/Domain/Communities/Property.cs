namespace ComunitApp.Domain.Communities;

public enum PropertyKind { Residential, Commercial }

public sealed class Property
{
    private Property() { }
    public Property(Guid communityId, Guid id, string name, PropertyKind kind)
    {
        if (communityId == Guid.Empty || id == Guid.Empty) throw new DomainRuleException("property.id.invalid");
        CommunityId = communityId;
        Id = id;
        ChangeDetails(name, kind);
    }
    public Guid CommunityId { get; private set; }
    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public PropertyKind Kind { get; private set; }
    public long Version { get; private set; } = 1;
    public bool IsArchived { get; private set; }
    public static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= 100;
    public static bool ValidKind(string? kind) => kind is "Residential" or "Commercial";

    public void ChangeDetails(string name, PropertyKind kind)
    {
        if (!ValidName(name)) throw new DomainRuleException("property.name.invalid");
        if (!Enum.IsDefined(kind)) throw new DomainRuleException("property.kind.invalid");
        Name = name.Trim();
        Kind = kind;
    }
}
