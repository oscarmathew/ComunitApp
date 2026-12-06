using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Coefficients;
using FluentValidation;

namespace ComunitApp.Application.Coefficients;

public sealed record PropertyCoefficientSnapshot(long Version, Guid? PolicyRevisionId, decimal? Value, DateTimeOffset? EffectiveFrom);
public sealed record PropertyCoefficientState(string Model, long PolicyVersion, long Version, string? Value, DateTimeOffset? EffectiveFrom);
public sealed record PropertyCoefficientHistory(Guid Id, string Model, long PolicyVersion, long Version, string Value,
    string Reason, Guid ChangedByUserId, string? ChangedByName, DateTimeOffset EffectiveFrom);
public sealed record PropertyCoefficientInput(string Value, string Reason, long Version, long PolicyVersion);
public sealed class PropertyCoefficientInputValidator : AbstractValidator<PropertyCoefficientInput>
{
    public PropertyCoefficientInputValidator()
    {
        RuleFor(input => input.Value).Must(value => PropertyCoefficientRevision.TryParse(value, out _)).WithErrorCode("coefficient.value.invalid");
        RuleFor(input => input.Reason).Must(CoefficientPolicyRevision.ValidReason).WithErrorCode("coefficient.reason.invalid");
        RuleFor(input => input.Version).InclusiveBetween(0, long.MaxValue - 1).WithErrorCode("version.invalid");
        RuleFor(input => input.PolicyVersion).GreaterThan(0).WithErrorCode("coefficient.policy.required");
    }
}
public interface IPropertyCoefficientRepository
{
    Task<PropertyCoefficientSnapshot?> GetAsAdministratorAsync(Guid communityId, Guid propertyId, Guid userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<PropertyCoefficientHistory>> HistoryAsAdministratorAsync(Guid communityId, Guid propertyId, Guid userId, PageQuery page, CancellationToken cancellationToken);
    Task<WriteStatus> AppendAsAdministratorAsync(PropertyCoefficientRevision revision, long expectedVersion, Guid userId, CancellationToken cancellationToken);
}
public sealed class PropertyCoefficientService(IPropertyCoefficientRepository coefficients, ICoefficientPolicyRepository policies,
    ICurrentAccount current, TimeProvider time) : BaseLogic(current)
{
    public async Task<Outcome<PropertyCoefficientState>> GetAsync(Guid communityId, Guid propertyId, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<PropertyCoefficientState>.Fail(Failure.Unauthorized);
        var policy = await policies.GetAsAdministratorAsync(communityId, CurrentUserId.Value, cancellationToken);
        if (policy is null) return Outcome<PropertyCoefficientState>.Fail(Failure.NotFound);
        var state = await coefficients.GetAsAdministratorAsync(communityId, propertyId, CurrentUserId.Value, cancellationToken);
        if (state is null) return Outcome<PropertyCoefficientState>.Fail(Failure.NotFound);
        var applicable = policy.RevisionId.HasValue && state.PolicyRevisionId == policy.RevisionId;
        return Outcome<PropertyCoefficientState>.Success(new(policy.Model, policy.Version, state.Version,
            applicable && state.Value.HasValue ? PropertyCoefficientRevision.Format(state.Value.Value) : null, applicable ? state.EffectiveFrom : null));
    }
    public async Task<Outcome<IReadOnlyList<PropertyCoefficientHistory>>> HistoryAsync(Guid communityId, Guid propertyId, PageQuery page, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue || await coefficients.GetAsAdministratorAsync(communityId, propertyId, CurrentUserId.Value, cancellationToken) is null)
            return Outcome<IReadOnlyList<PropertyCoefficientHistory>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<IReadOnlyList<PropertyCoefficientHistory>, PageQuery>(new PageQueryValidator(), page);
        if (invalid is not null) return invalid;
        return Outcome<IReadOnlyList<PropertyCoefficientHistory>>.Success(await coefficients.HistoryAsAdministratorAsync(communityId, propertyId, CurrentUserId.Value, page, cancellationToken));
    }
    public async Task<Outcome<bool>> ChangeAsync(Guid communityId, Guid propertyId, PropertyCoefficientInput input, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<bool>.Fail(Failure.Unauthorized);
        var policy = await policies.GetAsAdministratorAsync(communityId, CurrentUserId.Value, cancellationToken);
        var state = await coefficients.GetAsAdministratorAsync(communityId, propertyId, CurrentUserId.Value, cancellationToken);
        if (policy is null || state is null) return Outcome<bool>.Fail(Failure.NotFound);
        var invalid = Validation.Check<bool, PropertyCoefficientInput>(new PropertyCoefficientInputValidator(), input);
        if (invalid is not null) return invalid;
        if (policy.Version != input.PolicyVersion || state.Version != input.Version) return Outcome<bool>.Fail(Failure.Conflict);
        if (!policy.RevisionId.HasValue) return Outcome<bool>.Invalid("policyVersion", "coefficient.policy.required");
        PropertyCoefficientRevision.TryParse(input.Value, out var value);
        var model = Enum.Parse<CoefficientModel>(policy.Model);
        if (!PropertyCoefficientRevision.ValidValue(value, model)) return Outcome<bool>.Invalid("value", "coefficient.value.invalid");
        if (state.PolicyRevisionId == policy.RevisionId && state.Value == value) return Outcome<bool>.Invalid("value", "coefficient.value.unchanged");
        var revision = new PropertyCoefficientRevision(communityId, propertyId, Guid.NewGuid(), policy.RevisionId.Value,
            input.Version + 1, value, model, input.Reason, CurrentUserId.Value, time.GetUtcNow());
        return await coefficients.AppendAsAdministratorAsync(revision, input.Version, CurrentUserId.Value, cancellationToken) switch
        {
            WriteStatus.Updated => Outcome<bool>.Success(true),
            WriteStatus.Conflict => Outcome<bool>.Fail(Failure.Conflict),
            _ => Outcome<bool>.Fail(Failure.NotFound),
        };
    }
}
