using System.Numerics;
using ComunitApp.Domain.Coefficients;
using ComunitApp.Domain.Communities;

namespace ComunitApp.Domain.Allocation;

public sealed record AllocationShareInput(Guid PropertyId, string PropertyName, decimal Weight);
public sealed record AllocationShare(Guid PropertyId, string PropertyName, decimal Weight, decimal Amount);

public static class AllocationCalculator
{
    public const decimal MaximumAmount = 999999999999.99m;
    private const int WeightScale = 6;

    public static bool ValidAmount(decimal amount) => amount > 0 && amount <= MaximumAmount && decimal.Round(amount, 2) == amount;

    // Largest remainder method over integer cents with exact BigInteger arithmetic.
    public static IReadOnlyList<AllocationShare> Split(decimal amount, IReadOnlyList<AllocationShareInput> participants)
    {
        if (!ValidAmount(amount)) throw new DomainRuleException("allocation.amount.invalid");
        if (participants is null || participants.Count == 0) throw new DomainRuleException("allocation.participants.empty");
        if (participants.Any(item => item.PropertyId == Guid.Empty || item.Weight < 0 || item.Weight > PropertyCoefficientRevision.MaximumValue || decimal.Round(item.Weight, WeightScale) != item.Weight) ||
            participants.Select(item => item.PropertyId).Distinct().Count() != participants.Count)
            throw new DomainRuleException("allocation.participants.invalid");
        var weights = participants.Select(item => new BigInteger(item.Weight * 1000000m)).ToList();
        var total = weights.Aggregate(BigInteger.Zero, (sum, value) => sum + value);
        if (total.IsZero) throw new DomainRuleException("allocation.weights.zero");
        var cents = new BigInteger(amount * 100m);
        var shares = participants.Select((item, index) =>
        {
            var quotient = BigInteger.DivRem(cents * weights[index], total, out var remainder);
            return (Item: item, Cents: quotient, Remainder: remainder);
        }).ToList();
        var leftover = (int)(cents - shares.Aggregate(BigInteger.Zero, (sum, share) => sum + share.Cents));
        var bonus = shares.Select((share, index) => (share, index))
            .OrderByDescending(entry => entry.share.Remainder)
            .ThenBy(entry => entry.share.Item.PropertyName, StringComparer.Ordinal)
            .ThenBy(entry => entry.share.Item.PropertyId)
            .Take(leftover).Select(entry => entry.index).ToHashSet();
        return shares.Select((share, index) => new AllocationShare(share.Item.PropertyId, share.Item.PropertyName, share.Item.Weight,
            (decimal)(share.Cents + (bonus.Contains(index) ? 1 : 0)) / 100m)).ToList();
    }

    public static bool IsArchivedAt(IEnumerable<(string Action, DateTimeOffset At, long Version)> audits, DateTimeOffset instant)
    {
        var latest = audits.Where(audit => audit.At <= instant).OrderByDescending(audit => audit.At).ThenByDescending(audit => audit.Version).FirstOrDefault();
        return latest.Action == ArchiveAudit.Archived;
    }
}
