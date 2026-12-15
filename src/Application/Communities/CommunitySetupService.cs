using ComunitApp.Application.Coefficients;
using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Coefficients;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Application.Communities;

public sealed record SetupStep(string Id, bool Required, string State, long Count, long Missing, string? Detail);
public sealed record CommunitySetupDetails(Guid CommunityId, string Status, string CurrentStep, IReadOnlyList<string> Skipped,
    long Version, DateTimeOffset? ActivatedAt, bool CanActivate, IReadOnlyList<SetupStep> Steps);
public sealed record SetupProgressInput(long Version, string CurrentStep, IReadOnlyList<string>? Skipped);
public sealed record SetupActivationInput(long Version);

public sealed record SetupSnapshot(string Status, string CurrentStep, IReadOnlyList<string> Skipped, long Version,
    DateTimeOffset? ActivatedAt, long Properties, long People, long PropertiesWithoutOwner, long Board, long Accounts,
    long Categories, long Rules, long BudgetDrafts, long ApprovedBudgets, long Dues, long Invitations, long Members);

public enum SetupWriteStatus { Written, NotFound, Conflict, AlreadyActive }

public interface ICommunitySetupRepository
{
    Task<SetupSnapshot?> ReadAsAdministratorAsync(Guid communityId, Guid actor, CancellationToken cancellationToken);
    Task<SetupWriteStatus> SaveProgressAsync(Guid communityId, Guid actor, SetupProgressInput input, DateTimeOffset now,
        CancellationToken cancellationToken);
    Task<SetupWriteStatus> ActivateAsync(Guid communityId, Guid actor, long version, DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed class CommunitySetupService(ICommunitySetupRepository setups, ICoefficientReviewReader coefficients,
    ICurrentAccount current) : BaseLogic(current)
{
    public async Task<Outcome<CommunitySetupDetails>> GetAsync(Guid communityId, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<CommunitySetupDetails>.Fail(Failure.Unauthorized);
        var setup = await ReadAsync(communityId, CurrentUserId.Value, cancellationToken);
        return setup is null ? Outcome<CommunitySetupDetails>.Fail(Failure.NotFound) : Outcome<CommunitySetupDetails>.Success(setup);
    }

    public async Task<Outcome<CommunitySetupDetails>> SaveProgressAsync(Guid communityId, SetupProgressInput input,
        CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<CommunitySetupDetails>.Fail(Failure.Unauthorized);
        if (input.Version < 1) return Outcome<CommunitySetupDetails>.Invalid("version", "version.invalid");
        if (!CommunitySetupSteps.IsStep(input.CurrentStep))
            return Outcome<CommunitySetupDetails>.Invalid("currentStep", "setup.step.invalid");
        if ((input.Skipped ?? []).Any(step => !CommunitySetupSteps.CanSkip(step)))
            return Outcome<CommunitySetupDetails>.Invalid("skipped", "setup.skip.invalid");
        var status = await setups.SaveProgressAsync(communityId, CurrentUserId.Value, input, DateTimeOffset.UtcNow, cancellationToken);
        if (status == SetupWriteStatus.AlreadyActive) return Outcome<CommunitySetupDetails>.Fail(Failure.Conflict);
        return await AfterWriteAsync(communityId, status, cancellationToken);
    }

    public async Task<Outcome<CommunitySetupDetails>> ActivateAsync(Guid communityId, SetupActivationInput input,
        CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<CommunitySetupDetails>.Fail(Failure.Unauthorized);
        if (input.Version < 1) return Outcome<CommunitySetupDetails>.Invalid("version", "version.invalid");
        var setup = await ReadAsync(communityId, CurrentUserId.Value, cancellationToken);
        if (setup is null) return Outcome<CommunitySetupDetails>.Fail(Failure.NotFound);
        if (setup.Status == CommunitySetupStatus.Active) return Outcome<CommunitySetupDetails>.Success(setup);
        if (setup.Version != input.Version) return Outcome<CommunitySetupDetails>.Fail(Failure.Conflict);
        if (!setup.CanActivate) return Outcome<CommunitySetupDetails>.Invalid("steps", "setup.requirements.missing");
        var status = await setups.ActivateAsync(communityId, CurrentUserId.Value, input.Version, DateTimeOffset.UtcNow, cancellationToken);
        return await AfterWriteAsync(communityId, status, cancellationToken);
    }

    private async Task<Outcome<CommunitySetupDetails>> AfterWriteAsync(Guid communityId, SetupWriteStatus status,
        CancellationToken cancellationToken)
    {
        if (status == SetupWriteStatus.NotFound) return Outcome<CommunitySetupDetails>.Fail(Failure.NotFound);
        if (status == SetupWriteStatus.Conflict) return Outcome<CommunitySetupDetails>.Fail(Failure.Conflict);
        var setup = await ReadAsync(communityId, CurrentUserId!.Value, cancellationToken);
        return setup is null ? Outcome<CommunitySetupDetails>.Fail(Failure.NotFound) : Outcome<CommunitySetupDetails>.Success(setup);
    }

    private async Task<CommunitySetupDetails?> ReadAsync(Guid communityId, Guid actor, CancellationToken cancellationToken)
    {
        var snapshot = await setups.ReadAsAdministratorAsync(communityId, actor, cancellationToken);
        if (snapshot is null) return null;
        var review = await coefficients.ReadAsAdministratorAsync(communityId, actor, new PageQuery(1, 1), false, cancellationToken);
        if (review is null) return null;
        var assessment = CoefficientSetAssessment.Evaluate(Enum.Parse<CoefficientModel>(review.Model), review.PolicyVersion,
            review.PropertyCount, review.PendingCount, review.Total);
        return CommunitySetupReadiness.Evaluate(communityId, snapshot, assessment.Status, review.PropertyCount, review.PendingCount);
    }
}

public static class CommunitySetupReadiness
{
    public static CommunitySetupDetails Evaluate(Guid communityId, SetupSnapshot snapshot, CoefficientSetStatus coefficients,
        long coefficientProperties, long coefficientPending)
    {
        var skipped = snapshot.Skipped.Where(CommunitySetupSteps.CanSkip).ToArray();
        var steps = CommunitySetupSteps.Ordered.Select(id => id switch
        {
            "general" => Step(id, true, 1, 0, null, skipped),
            "properties" => Step(id, snapshot.Properties > 0, snapshot.Properties, 0, null, skipped),
            "people" => Step(id, snapshot.People > 0 && snapshot.PropertiesWithoutOwner == 0, snapshot.People,
                snapshot.PropertiesWithoutOwner, null, skipped),
            "coefficients" => Step(id, coefficients == CoefficientSetStatus.Valid, coefficientProperties - coefficientPending,
                coefficientPending, coefficients.ToString(), skipped),
            "board" => Step(id, snapshot.Board > 0, snapshot.Board, 0, null, skipped),
            "accounts" => Step(id, snapshot.Accounts > 0, snapshot.Accounts, 0, null, skipped),
            "categories" => Step(id, snapshot.Categories > 0, snapshot.Categories, 0, null, skipped),
            "rules" => Step(id, snapshot.Rules > 0, snapshot.Rules, 0, null, skipped),
            "budget" => Step(id, snapshot.ApprovedBudgets > 0, snapshot.ApprovedBudgets, 0,
                snapshot.ApprovedBudgets == 0 && snapshot.BudgetDrafts > 0 ? "Draft" : null, skipped),
            "dues" => Step(id, snapshot.Dues > 0, snapshot.Dues, 0, null, skipped),
            _ => Step(id, snapshot.Invitations + snapshot.Members > 0, snapshot.Invitations + snapshot.Members, 0, null, skipped),
        }).ToArray();
        var canActivate = snapshot.Status == CommunitySetupStatus.Configuring &&
            steps.Where(step => step.Required).All(step => step.State == "Done");
        return new(communityId, snapshot.Status, snapshot.CurrentStep, skipped, snapshot.Version, snapshot.ActivatedAt, canActivate, steps);
    }

    private static SetupStep Step(string id, bool done, long count, long missing, string? detail, string[] skipped) =>
        new(id, CommunitySetupSteps.Required.Contains(id), done ? "Done" : skipped.Contains(id) ? "Skipped" : "Pending",
            count, missing, detail);
}
