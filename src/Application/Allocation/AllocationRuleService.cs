using System.Globalization;
using System.Text.RegularExpressions;
using ComunitApp.Application.Common;
using ComunitApp.Application.Identity;
using ComunitApp.Domain.Allocation;
using ComunitApp.Domain.Communities;
using FluentValidation;

namespace ComunitApp.Application.Allocation;

public sealed record AllocationRuleSummary(Guid Id, string Name, string Method, Guid? ExpenseCategoryId, int ParticipantCount, long Version, DateTimeOffset EffectiveFrom);
public sealed record AllocationRuleDetails(Guid Id, string Name, string Method, Guid? ExpenseCategoryId, IReadOnlyList<Guid> PropertyIds, long Version, DateTimeOffset EffectiveFrom);
public sealed record AllocationRuleHistory(Guid Id, long Version, string Name, string Method, Guid? ExpenseCategoryId, IReadOnlyList<Guid> PropertyIds,
    string Reason, Guid ChangedByUserId, string? ChangedByName, DateTimeOffset EffectiveFrom);
public sealed record AllocationRuleInput(string Name, string Method, Guid? ExpenseCategoryId, IReadOnlyList<Guid> PropertyIds, string Reason, long Version);
public sealed record AllocationPreviewInput(string Amount, DateTimeOffset? At);
public sealed record AllocationPreviewParticipant(Guid PropertyId, string PropertyName, bool Archived, decimal? Coefficient);
public sealed record AllocationPreviewData(AllocationMethod Method, IReadOnlyList<AllocationPreviewParticipant> Participants, long RuleVersion = 0, string RuleName = "");
public sealed record AllocationPreviewShare(Guid PropertyId, string PropertyName, string Weight, string Amount);
public sealed record AllocationPreviewExclusion(Guid PropertyId, string PropertyName, string Reason);
public sealed record AllocationPreview(string Amount, string Method, DateTimeOffset At, IReadOnlyList<AllocationPreviewShare> Shares, IReadOnlyList<AllocationPreviewExclusion> Excluded, long RuleVersion = 0, string RuleName = "");
public enum AllocationWriteStatus { NotFound, Updated, Conflict, NameInUse, ReferencesInvalid }

public sealed class AllocationRuleInputValidator : AbstractValidator<AllocationRuleInput>
{
    public AllocationRuleInputValidator()
    {
        RuleFor(input => input.Name).Must(AllocationRule.ValidName).WithErrorCode("allocation.name.invalid");
        RuleFor(input => input.Method).Must(method => Enum.TryParse<AllocationMethod>(method, false, out var parsed) && Enum.IsDefined(parsed) &&
            !int.TryParse(method, out _)).WithErrorCode("allocation.method.invalid");
        RuleFor(input => input.ExpenseCategoryId).Must(id => id != Guid.Empty).WithErrorCode("allocation.category.invalid");
        RuleFor(input => input.PropertyIds).Must(ids => ids is { Count: > 0 and <= AllocationRule.MaximumParticipants } &&
            !ids.Contains(Guid.Empty) && ids.Distinct().Count() == ids.Count).WithErrorCode("allocation.participants.invalid");
        RuleFor(input => input.Reason).Must(AllocationRule.ValidReason).WithErrorCode("allocation.reason.invalid");
        RuleFor(input => input.Version).InclusiveBetween(0, long.MaxValue - 1).WithErrorCode("version.invalid");
    }
}

public sealed class AllocationPreviewInputValidator : AbstractValidator<AllocationPreviewInput>
{
    public AllocationPreviewInputValidator() =>
        RuleFor(input => input.Amount).Must(amount => AllocationRuleService.TryParseAmount(amount, out _)).WithErrorCode("allocation.amount.invalid");
}

public interface IAllocationRuleRepository
{
    Task<IReadOnlyList<AllocationRuleSummary>?> ListAsAdministratorAsync(Guid communityId, Guid userId, PageQuery page, CancellationToken cancellationToken);
    Task<AllocationRuleDetails?> GetAsAdministratorAsync(Guid communityId, Guid ruleId, Guid userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<AllocationRuleHistory>> HistoryAsAdministratorAsync(Guid communityId, Guid ruleId, Guid userId, PageQuery page, CancellationToken cancellationToken);
    Task<AllocationWriteStatus> AppendAsAdministratorAsync(AllocationRuleRevision revision, long expectedVersion, Guid userId, CancellationToken cancellationToken);
    Task<AllocationPreviewData?> PreviewDataAsAdministratorAsync(Guid communityId, Guid ruleId, DateTimeOffset at, Guid userId, CancellationToken cancellationToken);
}

public sealed class AllocationRuleService(IAllocationRuleRepository rules, ICurrentAccount current, TimeProvider time) : BaseLogic(current)
{
    public static bool TryParseAmount(string? text, out decimal value)
    {
        value = 0;
        return text is not null && text.Length <= 16 &&
            Regex.IsMatch(text, @"\A[0-9]{1,12}(\.[0-9]{1,2})?\z", RegexOptions.CultureInvariant) &&
            decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) && AllocationCalculator.ValidAmount(value);
    }

    public async Task<Outcome<IReadOnlyList<AllocationRuleSummary>>> ListAsync(Guid communityId, PageQuery page, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<IReadOnlyList<AllocationRuleSummary>>.Fail(Failure.Unauthorized);
        var invalid = Validation.Check<IReadOnlyList<AllocationRuleSummary>, PageQuery>(new PageQueryValidator("name"), page);
        if (invalid is not null) return invalid;
        var items = await rules.ListAsAdministratorAsync(communityId, CurrentUserId.Value, page, cancellationToken);
        return items is null ? Outcome<IReadOnlyList<AllocationRuleSummary>>.Fail(Failure.NotFound) : Outcome<IReadOnlyList<AllocationRuleSummary>>.Success(items);
    }

    public async Task<Outcome<AllocationRuleDetails>> GetAsync(Guid communityId, Guid ruleId, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<AllocationRuleDetails>.Fail(Failure.Unauthorized);
        var rule = await rules.GetAsAdministratorAsync(communityId, ruleId, CurrentUserId.Value, cancellationToken);
        return rule is null ? Outcome<AllocationRuleDetails>.Fail(Failure.NotFound) : Outcome<AllocationRuleDetails>.Success(rule);
    }

    public async Task<Outcome<IReadOnlyList<AllocationRuleHistory>>> HistoryAsync(Guid communityId, Guid ruleId, PageQuery page, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue || await rules.GetAsAdministratorAsync(communityId, ruleId, CurrentUserId.Value, cancellationToken) is null)
            return Outcome<IReadOnlyList<AllocationRuleHistory>>.Fail(Failure.NotFound);
        var invalid = Validation.Check<IReadOnlyList<AllocationRuleHistory>, PageQuery>(new PageQueryValidator(), page);
        if (invalid is not null) return invalid;
        return Outcome<IReadOnlyList<AllocationRuleHistory>>.Success(await rules.HistoryAsAdministratorAsync(communityId, ruleId, CurrentUserId.Value, page, cancellationToken));
    }

    public async Task<Outcome<Guid>> CreateAsync(Guid communityId, AllocationRuleInput input, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<Guid>.Fail(Failure.Unauthorized);
        if (input.Version != 0) return Outcome<Guid>.Invalid("version", "version.invalid");
        var ruleId = Guid.NewGuid();
        var result = await AppendAsync(communityId, ruleId, input, cancellationToken);
        return result.Error is null ? Outcome<Guid>.Success(ruleId) : new(default, result.Error, result.ValidationErrors);
    }

    public async Task<Outcome<bool>> ChangeAsync(Guid communityId, Guid ruleId, AllocationRuleInput input, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<bool>.Fail(Failure.Unauthorized);
        var existing = await rules.GetAsAdministratorAsync(communityId, ruleId, CurrentUserId.Value, cancellationToken);
        if (existing is null) return Outcome<bool>.Fail(Failure.NotFound);
        if (input.Version < 1) return Outcome<bool>.Invalid("version", "version.invalid");
        if (existing.Version != input.Version) return Outcome<bool>.Fail(Failure.Conflict);
        return await AppendAsync(communityId, ruleId, input, cancellationToken);
    }

    public async Task<Outcome<AllocationPreview>> PreviewAsync(Guid communityId, Guid ruleId, AllocationPreviewInput input, CancellationToken cancellationToken)
    {
        if (!CurrentUserId.HasValue) return Outcome<AllocationPreview>.Fail(Failure.Unauthorized);
        var invalid = Validation.Check<AllocationPreview, AllocationPreviewInput>(new AllocationPreviewInputValidator(), input);
        if (invalid is not null) return invalid;
        if (input.At is { } requested && requested == default) return Outcome<AllocationPreview>.Invalid("at", "allocation.at.invalid");
        var at = (input.At ?? time.GetUtcNow()).ToUniversalTime();
        var data = await rules.PreviewDataAsAdministratorAsync(communityId, ruleId, at, CurrentUserId.Value, cancellationToken);
        if (data is null) return Outcome<AllocationPreview>.Fail(Failure.NotFound);
        TryParseAmount(input.Amount, out var amount);
        var excluded = data.Participants.Where(item => item.Archived)
            .Select(item => new AllocationPreviewExclusion(item.PropertyId, item.PropertyName, "allocation.excluded.archived")).ToList();
        var eligible = data.Participants.Where(item => !item.Archived).ToList();
        if (eligible.Count == 0) return Outcome<AllocationPreview>.Invalid("participants", "allocation.participants.empty");
        if (data.Method == AllocationMethod.Coefficient && eligible.Any(item => item.Coefficient is null))
            return Outcome<AllocationPreview>.Invalid("participants", "allocation.coefficients.incomplete");
        var inputs = eligible.Select(item => new AllocationShareInput(item.PropertyId, item.PropertyName,
            data.Method == AllocationMethod.Equal ? 1m : item.Coefficient!.Value)).ToList();
        IReadOnlyList<AllocationShare> shares;
        try { shares = AllocationCalculator.Split(amount, inputs); }
        catch (DomainRuleException exception) { return Outcome<AllocationPreview>.Invalid("participants", exception.Message); }
        return Outcome<AllocationPreview>.Success(new(Format(amount), data.Method.ToString(), at,
            shares.Select(share => new AllocationPreviewShare(share.PropertyId, share.PropertyName,
                share.Weight.ToString("0.######", CultureInfo.InvariantCulture), Format(share.Amount))).ToList(), excluded, data.RuleVersion, data.RuleName));
    }

    private static string Format(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private async Task<Outcome<bool>> AppendAsync(Guid communityId, Guid ruleId, AllocationRuleInput input, CancellationToken cancellationToken)
    {
        var invalid = Validation.Check<bool, AllocationRuleInput>(new AllocationRuleInputValidator(), input);
        if (invalid is not null) return invalid;
        var revision = new AllocationRuleRevision(communityId, ruleId, Guid.NewGuid(), input.Version + 1, input.Name,
            Enum.Parse<AllocationMethod>(input.Method), input.ExpenseCategoryId, input.PropertyIds, input.Reason, CurrentUserId!.Value, time.GetUtcNow());
        return await rules.AppendAsAdministratorAsync(revision, input.Version, CurrentUserId.Value, cancellationToken) switch
        {
            AllocationWriteStatus.Updated => Outcome<bool>.Success(true),
            AllocationWriteStatus.Conflict => Outcome<bool>.Fail(Failure.Conflict),
            AllocationWriteStatus.NameInUse => Outcome<bool>.Invalid("name", "allocation.name.duplicate"),
            AllocationWriteStatus.ReferencesInvalid => Outcome<bool>.Invalid("propertyIds", "allocation.references.invalid"),
            _ => Outcome<bool>.Fail(Failure.NotFound),
        };
    }
}
