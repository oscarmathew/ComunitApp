using ComunitApp.Application.Allocation;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Assessments;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Application.Assessments;

public sealed record AssessmentPreviewInput(Guid RuleId, string Amount, IReadOnlyList<ScheduledAmount> Installments);
public sealed record AssessmentPreview(AllocationPreview Allocation, IReadOnlyList<ScheduledAmount> Installments);

public sealed class AssessmentPreviewService(AllocationRuleService rules)
{
    public async Task<Outcome<AssessmentPreview>> PreviewAsync(Guid communityId, AssessmentPreviewInput input, CancellationToken ct)
    {
        var allocation = await rules.PreviewAsync(communityId, input.RuleId, new(input.Amount, null), ct);
        if (allocation.Error is not null)
            return new(default, allocation.Error, allocation.ValidationErrors);

        AllocationRuleService.TryParseAmount(input.Amount, out var total);
        try
        {
            var schedule = AssessmentSchedule.Validate(total, input.Installments);
            return Outcome<AssessmentPreview>.Success(new(allocation.Value!, schedule));
        }
        catch (DomainRuleException error)
        {
            return Outcome<AssessmentPreview>.Invalid("installments", error.Message);
        }
    }
}
