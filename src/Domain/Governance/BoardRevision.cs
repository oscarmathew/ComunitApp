using ComunitApp.Domain.Communities;
namespace ComunitApp.Domain.Governance;

public sealed class BoardSeat
{
    public static readonly Guid PresidentRoleId = new("b0a00000-0000-4000-8000-000000000001");
    private BoardSeat() { }
    public BoardSeat(Guid community, Guid revision, Guid role, string name, Guid? person)
    {
        if (community == Guid.Empty || revision == Guid.Empty || role == Guid.Empty || person == Guid.Empty || !ValidName(name))
            throw new DomainRuleException("board.seat.invalid");
        CommunityId = community; RevisionId = revision; RoleId = role; PersonId = person;
        IsPresident = role == PresidentRoleId; Name = IsPresident ? "President" : name.Trim(); NormalizedName = Name.ToUpperInvariant();
    }
    public Guid CommunityId { get; private set; }
    public Guid RevisionId { get; private set; }
    public Guid RoleId { get; private set; }
    public string Name { get; private set; } = "";
    public string NormalizedName { get; private set; } = "";
    public bool IsPresident { get; private set; }
    public Guid? PersonId { get; private set; }
    public static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= 100;
}

public sealed class BoardRevision
{
    private readonly List<BoardSeat> _seats = [];
    private BoardRevision() { }
    public BoardRevision(Guid community, Guid id, long version, bool confirmed, DateOnly effectiveOn,
        Guid actor, DateTimeOffset at, string reason, IReadOnlyList<BoardSeat> seats)
    {
        if (community == Guid.Empty || id == Guid.Empty || actor == Guid.Empty || version < 1 || at == default || at.Offset != TimeSpan.Zero ||
            effectiveOn == default || !ValidReason(reason) || seats.Count is < 1 or > 100 ||
            seats.Any(x => x.CommunityId != community || x.RevisionId != id) || seats.Select(x => x.RoleId).Distinct().Count() != seats.Count ||
            seats.Select(x => x.NormalizedName).Distinct().Count() != seats.Count || seats.Count(x => x.IsPresident) != 1 ||
            (confirmed && !seats.Single(x => x.IsPresident).PersonId.HasValue)) throw new DomainRuleException("board.revision.invalid");
        CommunityId = community; Id = id; Version = version; Confirmed = confirmed; EffectiveOn = effectiveOn;
        ActorUserId = actor; At = at; Reason = reason.Trim(); _seats.AddRange(seats);
    }
    public Guid CommunityId { get; private set; }
    public Guid Id { get; private set; }
    public long Version { get; private set; }
    public bool Confirmed { get; private set; }
    public DateOnly EffectiveOn { get; private set; }
    public Guid ActorUserId { get; private set; }
    public DateTimeOffset At { get; private set; }
    public string Reason { get; private set; } = "";
    public IReadOnlyList<BoardSeat> Seats => _seats.AsReadOnly();
    public static bool ValidReason(string? reason) => !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= 1000;
}
