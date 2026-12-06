using ComunitApp.Domain.Communities;

namespace ComunitApp.Domain.Ownerships;

public sealed class Ownership
{
    private Ownership() { }

    public Ownership(Guid communityId, Guid id, Guid propertyId, Guid personId, DateOnly validFrom,
        Guid createdByUserId, DateTimeOffset createdAt)
    {
        if (new[] { communityId, id, propertyId, personId, createdByUserId }.Any(value => value == Guid.Empty))
            throw new DomainRuleException("ownership.id.invalid");
        if (!ValidStart(validFrom)) throw new DomainRuleException("ownership.start.invalid");
        if (createdAt.Offset != TimeSpan.Zero) throw new DomainRuleException("ownership.audit.invalid");
        CommunityId = communityId;
        Id = id;
        PropertyId = propertyId;
        PersonId = personId;
        ValidFrom = validFrom;
        CreatedByUserId = createdByUserId;
        CreatedAt = createdAt;
    }

    public Guid CommunityId { get; private set; }
    public Guid Id { get; private set; }
    public Guid PropertyId { get; private set; }
    public Guid PersonId { get; private set; }
    public DateOnly ValidFrom { get; private set; }
    public DateOnly? ValidTo { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid? EndedByUserId { get; private set; }
    public DateTimeOffset? EndedAt { get; private set; }
    public bool IsSuperseded { get; private set; }
    public long Version { get; private set; } = 1;

    public static bool ValidStart(DateOnly date) => date != default;
    public static bool ValidEnd(DateOnly start, DateOnly end) => ValidStart(end) && end >= start;

    public void Supersede()
    {
        if (IsSuperseded) throw new DomainRuleException("ownership.superseded");
        IsSuperseded = true;
    }

    public void End(DateOnly validTo, Guid endedByUserId, DateTimeOffset endedAt)
    {
        if (IsSuperseded) throw new DomainRuleException("ownership.superseded");
        if (ValidTo.HasValue) throw new DomainRuleException("ownership.ended");
        if (!ValidEnd(ValidFrom, validTo)) throw new DomainRuleException("ownership.end.invalid");
        if (endedByUserId == Guid.Empty || endedAt.Offset != TimeSpan.Zero || endedAt < CreatedAt)
            throw new DomainRuleException("ownership.audit.invalid");
        ValidTo = validTo;
        EndedByUserId = endedByUserId;
        EndedAt = endedAt;
    }
}
