using System.Globalization;
using System.Text.RegularExpressions;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Domain.Coefficients;

public sealed class PropertyCoefficientRevision
{
    public const decimal MaximumValue = 9999999999999999999999.999999m;
    private PropertyCoefficientRevision() { }
    public PropertyCoefficientRevision(Guid communityId, Guid propertyId, Guid id, Guid policyRevisionId,
        long version, decimal value, CoefficientModel model, string reason, Guid changedByUserId, DateTimeOffset effectiveFrom)
    {
        if (communityId == Guid.Empty || propertyId == Guid.Empty || id == Guid.Empty || policyRevisionId == Guid.Empty || changedByUserId == Guid.Empty)
            throw new DomainRuleException("coefficient.id.invalid");
        if (version < 1) throw new DomainRuleException("version.invalid");
        if (!ValidValue(value, model)) throw new DomainRuleException("coefficient.value.invalid");
        if (!CoefficientPolicyRevision.ValidReason(reason)) throw new DomainRuleException("coefficient.reason.invalid");
        if (effectiveFrom == default || effectiveFrom.Offset != TimeSpan.Zero) throw new DomainRuleException("coefficient.effectiveFrom.invalid");
        CommunityId = communityId; PropertyId = propertyId; Id = id; PolicyRevisionId = policyRevisionId;
        Version = version; Value = value; Reason = reason.Trim(); ChangedByUserId = changedByUserId; EffectiveFrom = effectiveFrom;
    }
    public Guid CommunityId { get; private set; }
    public Guid PropertyId { get; private set; }
    public Guid Id { get; private set; }
    public Guid PolicyRevisionId { get; private set; }
    public long Version { get; private set; }
    public decimal Value { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public Guid ChangedByUserId { get; private set; }
    public DateTimeOffset EffectiveFrom { get; private set; }

    public static bool ValidValue(decimal value, CoefficientModel model) => Enum.IsDefined(model) &&
        value >= 0 && value <= MaximumValue && decimal.Round(value, 6) == value &&
        (model != CoefficientModel.Percentage || value <= 100);

    public static bool TryParse(string? text, out decimal value)
    {
        value = 0;
        return text is not null && text.Length <= 29 &&
            Regex.IsMatch(text, @"\A[0-9]{1,22}(\.[0-9]{1,6})?\z", RegexOptions.CultureInvariant) &&
            decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) && value <= MaximumValue;
    }
    public static string Format(decimal value) => value.ToString("0.######", CultureInfo.InvariantCulture);
}
