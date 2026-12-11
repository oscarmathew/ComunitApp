using ComunitApp.Application.Allocation;
using ComunitApp.Application.Common;
using ComunitApp.Domain.Assessments;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Application.Assessments;

public sealed record AssessmentPreviewInput(Guid RuleId, string Amount, IReadOnlyList<ScheduledAmount> Installments);
public sealed record AssessmentPreview(AllocationPreview Allocation, IReadOnlyList<ScheduledAmount> Installments, string Fingerprint);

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
            var result = allocation.Value!;
            // The calculation instant is audit metadata. Identical financial inputs must compare equal.
            var payload = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
            {
                communityId,
                input.RuleId,
                allocation = result with { At = default },
                schedule
            });
            var fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload));
            return Outcome<AssessmentPreview>.Success(new(result, schedule, fingerprint));
        }
        catch (DomainRuleException error)
        {
            return Outcome<AssessmentPreview>.Invalid("installments", error.Message);
        }
    }
}
