using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Domain.Coefficients;

public enum CoefficientSetStatus { ModelRequired, NoProperties, MissingValues, PercentageTotalInvalid, WeightTotalInvalid, Valid }

public sealed class CoefficientSetAssessment
{
    private CoefficientSetAssessment(CoefficientSetStatus status, string total) { Status = status; Total = total; }
    public CoefficientSetStatus Status { get; }
    public string Total { get; }

    public static CoefficientSetAssessment Evaluate(CoefficientModel model, long policyVersion, long propertyCount, long pendingCount, string total)
    {
        if (!Enum.IsDefined(model) || policyVersion < 0 || propertyCount < 0 || pendingCount < 0 || pendingCount > propertyCount ||
            total is null || total.Length > 128 || !Regex.IsMatch(total, @"\A[0-9]+(\.[0-9]{1,6})?\z", RegexOptions.CultureInvariant))
            throw new DomainRuleException("coefficient.set.invalid");
        // Sum fixed-scale integer units so even a set of maximum weights remains exact.
        var parts = total.Split('.');
        var units = BigInteger.Parse(parts[0], CultureInfo.InvariantCulture) * 1000000 +
            BigInteger.Parse(parts.Length == 1 ? "0" : parts[1].PadRight(6, '0'), CultureInfo.InvariantCulture);
        var whole = BigInteger.DivRem(units, 1000000, out var fraction);
        var fractionText = fraction.ToString("D6", CultureInfo.InvariantCulture).TrimEnd('0');
        var canonical = whole.ToString(CultureInfo.InvariantCulture) + (fractionText.Length == 0 ? "" : "." + fractionText);
        var status = policyVersion == 0 ? CoefficientSetStatus.ModelRequired :
            propertyCount == 0 ? CoefficientSetStatus.NoProperties :
            pendingCount > 0 ? CoefficientSetStatus.MissingValues :
            model == CoefficientModel.Percentage && units != 100000000 ? CoefficientSetStatus.PercentageTotalInvalid :
            model == CoefficientModel.RelativeWeight && units == 0 ? CoefficientSetStatus.WeightTotalInvalid : CoefficientSetStatus.Valid;
        return new(status, canonical);
    }
}
