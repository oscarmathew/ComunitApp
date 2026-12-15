namespace ComunitApp.Domain.Communities;

public static class CommunitySetupStatus
{
    public const string Configuring = "Configuring";
    public const string Active = "Active";
}

public static class CommunitySetupSteps
{
    public const string Summary = "summary";

    public static readonly IReadOnlyList<string> Ordered =
    [
        "general", "properties", "people", "coefficients", "board", "accounts",
        "categories", "rules", "budget", "dues", "invitations",
    ];

    public static readonly IReadOnlySet<string> Required = new HashSet<string>(StringComparer.Ordinal)
    {
        "general", "properties", "coefficients",
    };

    public static bool IsStep(string? step) => step is not null && (step == Summary || Ordered.Contains(step));

    public static bool CanSkip(string? step) => step is not null && Ordered.Contains(step) && !Required.Contains(step);
}

public sealed class CommunitySetup
{
    private CommunitySetup() { }

    public CommunitySetup(Guid communityId)
    {
        if (communityId == Guid.Empty) throw new DomainRuleException("community.id.invalid");
        CommunityId = communityId;
        Status = CommunitySetupStatus.Configuring;
        CurrentStep = CommunitySetupSteps.Ordered[0];
    }

    public Guid CommunityId { get; private set; }
    public string Status { get; private set; } = CommunitySetupStatus.Configuring;
    public string CurrentStep { get; private set; } = CommunitySetupSteps.Ordered[0];
    public string[] Skipped { get; private set; } = [];
    public long Version { get; private set; } = 1;
    public DateTimeOffset? UpdatedAt { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public DateTimeOffset? ActivatedAt { get; private set; }
    public Guid? ActivatedByUserId { get; private set; }
    public bool IsLegacy { get; private set; }
    public bool IsActive => Status == CommunitySetupStatus.Active;

    public void SaveProgress(string currentStep, IEnumerable<string> skipped, Guid actor, DateTimeOffset now)
    {
        if (IsActive) throw new DomainRuleException("setup.active");
        if (!CommunitySetupSteps.IsStep(currentStep)) throw new DomainRuleException("setup.step.invalid");
        var requested = skipped.ToHashSet(StringComparer.Ordinal);
        if (requested.Any(step => !CommunitySetupSteps.CanSkip(step))) throw new DomainRuleException("setup.skip.invalid");
        CurrentStep = currentStep;
        Skipped = CommunitySetupSteps.Ordered.Where(requested.Contains).ToArray();
        Touch(actor, now);
    }

    public void Activate(Guid actor, DateTimeOffset now)
    {
        if (IsActive) throw new DomainRuleException("setup.active");
        Status = CommunitySetupStatus.Active;
        CurrentStep = CommunitySetupSteps.Summary;
        ActivatedAt = now;
        ActivatedByUserId = actor;
        Touch(actor, now);
    }

    private void Touch(Guid actor, DateTimeOffset now)
    {
        if (actor == Guid.Empty) throw new DomainRuleException("setup.actor.invalid");
        UpdatedAt = now;
        UpdatedByUserId = actor;
        Version++;
    }
}
