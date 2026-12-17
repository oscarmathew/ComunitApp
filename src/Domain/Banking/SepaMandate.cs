namespace ComunitApp.Domain.Banking;

public sealed class SepaMandate
{
    private SepaMandate() { }

    public Guid CommunityId { get; private set; }
    public Guid Id { get; private set; }
    public Guid PersonId { get; private set; }
    public string CreditorIdentifier { get; private set; } = null!;
    public string Reference { get; private set; } = null!;
    public DateOnly SignedOn { get; private set; }
    public byte[] ProtectedIban { get; private set; } = null!;
    public string IbanEnding { get; private set; } = null!;
    public string EvidenceReference { get; private set; } = null!;
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid? RevokedBy { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public string? RevocationReason { get; private set; }
}
