using ComunitApp.Application.Common;
using ComunitApp.Application.Communities;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Coefficients;
using FluentValidation;

namespace ComunitApp.Application.Coefficients;

public sealed record CoefficientPolicyState(string Model, long Version, DateTimeOffset? EffectiveFrom, string? Reason, Guid? RevisionId = null);
public sealed record CoefficientPolicyRevisionDetails(Guid Id, string Model, long Version, DateTimeOffset EffectiveFrom,
    string Reason, Guid ChangedByUserId, string? ChangedByName);
public sealed record CoefficientPolicyInput(string Model, string Reason, long Version);

public sealed class CoefficientPolicyInputValidator : AbstractValidator<CoefficientPolicyInput>
{
    public CoefficientPolicyInputValidator()
    {
        RuleFor(input => input.Model).Must(CoefficientPolicyRevision.ValidModel).WithErrorCode("coefficient.model.invalid");
        RuleFor(input => input.Reason).Must(CoefficientPolicyRevision.ValidReason).WithErrorCode("coefficient.reason.invalid");
        RuleFor(input => input.Version).InclusiveBetween(0, long.MaxValue - 1).WithErrorCode("version.invalid");
    }
}

public interface ICoefficientPolicyRepository
{
    Task<CoefficientPolicyState?> GetAsAdministratorAsync(Guid communityId, Guid userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<CoefficientPolicyRevisionDetails>> HistoryAsAdministratorAsync(Guid communityId, Guid userId, PageQuery page, CancellationToken cancellationToken);
    Task<WriteStatus> AppendAsAdministratorAsync(CoefficientPolicyRevision revision, long expectedVersion, Guid userId, CancellationToken cancellationToken);
}

public sealed class CoefficientPolicyService(ICoefficientPolicyRepository policies, ICommunityAccessPolicy access,
    ICurrentAccount current, TimeProvider time) : BaseLogic(current)
{
    public async Task<Outcome<CoefficientPolicyState>> GetAsync(Guid communityId, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<CoefficientPolicyState>.Fail(Failure.Unauthorized);
        var state = await policies.GetAsAdministratorAsync(communityId, CurrentUserId.Value, cancellationToken);
        return state is null ? Outcome<CoefficientPolicyState>.Fail(Failure.NotFound) : Outcome<CoefficientPolicyState>.Success(state);
    }

    public async Task<Outcome<IReadOnlyList<CoefficientPolicyRevisionDetails>>> HistoryAsync(Guid communityId, PageQuery page, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue || !await access.CanAdministerAsync(communityId, cancellationToken))
            return Outcome<IReadOnlyList<CoefficientPolicyRevisionDetails>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<IReadOnlyList<CoefficientPolicyRevisionDetails>, PageQuery>(new PageQueryValidator(), page);
        if (invalid is not null) return invalid;
        return Outcome<IReadOnlyList<CoefficientPolicyRevisionDetails>>.Success(await policies.HistoryAsAdministratorAsync(
            communityId, CurrentUserId.Value, page, cancellationToken));
    }

    public async Task<Outcome<bool>> ChangeAsync(Guid communityId, CoefficientPolicyInput input, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<bool>.Fail(Failure.Unauthorized);
        var state = await policies.GetAsAdministratorAsync(communityId, CurrentUserId.Value, cancellationToken);
        if (state is null) return Outcome<bool>.Fail(Failure.NotFound);
        var invalid = Validation.Check<bool, CoefficientPolicyInput>(new CoefficientPolicyInputValidator(), input);
        if (invalid is not null) return invalid;
        if (state.Version != input.Version) return Outcome<bool>.Fail(Failure.Conflict);
        if (state.Version > 0 && state.Model == input.Model) return Outcome<bool>.Invalid("model", "coefficient.model.unchanged");
        var revision = new CoefficientPolicyRevision(communityId, Guid.NewGuid(), input.Version + 1,
            Enum.Parse<CoefficientModel>(input.Model), input.Reason, CurrentUserId.Value, time.GetUtcNow());
        return await policies.AppendAsAdministratorAsync(revision, input.Version, CurrentUserId.Value, cancellationToken) switch
        {
            WriteStatus.Updated => Outcome<bool>.Success(true),
            WriteStatus.Conflict => Outcome<bool>.Fail(Failure.Conflict),
            _ => Outcome<bool>.Fail(Failure.NotFound),
        };
    }
}
