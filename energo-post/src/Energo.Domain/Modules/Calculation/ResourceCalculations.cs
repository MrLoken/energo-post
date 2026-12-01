using Energo.Domain.Common;
using Energo.Domain.Modules.Metering;
using System.Numerics;
namespace Energo.Domain.Modules.Calculation;

public enum Dimension { Energy, Volume, Mass, Count, Area, Time, Currency, Custom }
public sealed record Unit
{
    public Guid Id { get; }
    public string Symbol { get; }
    public Dimension Dimension { get; }
    public decimal ToBaseFactor { get; }
    public Unit(Guid id, string symbol, Dimension dimension, decimal toBaseFactor)
    { Id = Rules.Id(id); Symbol = Rules.Text(symbol); Dimension = Rules.EnumValue(dimension); ToBaseFactor = Rules.Positive(Rules.Decimal(toBaseFactor)); }
    public decimal ConvertTo(decimal quantity, Unit target)
    { Rules.Require(Dimension == target.Dimension, "dimensionMismatch", "Cross-dimension conversion requires an explicit separate conversion model."); return quantity * ToBaseFactor / target.ToBaseFactor; }
}
public enum VatMode { Included, Excluded, Exempt }
public sealed record TariffRate
{
    public Guid ResourceId { get; }
    public Guid UnitId { get; }
    public string Zone { get; }
    public decimal Price { get; }
    public VatMode VatMode { get; }
    public decimal VatRate { get; }
    public TariffRate(Guid resourceId, Guid unitId, string zone, decimal price, VatMode vatMode, decimal vatRate)
    {
        ResourceId = Rules.Id(resourceId); UnitId = Rules.Id(unitId); Zone = Rules.Text(zone, 500);
        Price = Rules.NonNegative(Rules.Decimal(price)); VatMode = Rules.EnumValue(vatMode); VatRate = Rules.Fraction(vatRate);
        Rules.Require(vatMode != VatMode.Exempt || vatRate == 0, "invalidVat", "Exempt tariff must have zero VAT rate.");
    }
    public MoneyBreakdown Calculate(decimal quantity)
    {
        Rules.NonNegative(quantity); var raw = quantity * Price;
        var net = VatMode == VatMode.Included ? raw / (1 + VatRate) : raw;
        var gross = VatMode == VatMode.Excluded ? raw * (1 + VatRate) : raw;
        var roundedNet = MoneyBreakdown.Round(net); var roundedGross = MoneyBreakdown.Round(gross);
        return new(roundedNet, roundedGross - roundedNet);
    }
}
public sealed record MoneyBreakdown(decimal Net, decimal Vat)
{
    public decimal Gross => Net + Vat;
    public static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
}
public sealed record ConsumptionSlice(Period Period, decimal Quantity, bool Estimated);
public static class ConsumptionCalculator
{
    public static decimal Difference(decimal start, decimal end, decimal coefficient, decimal? modulus = null, int rolloverCount = 0)
    {
        Rules.NonNegative(start); Rules.NonNegative(end); Rules.Positive(coefficient);
        Rules.Require(rolloverCount >= 0 && (rolloverCount == 0 || modulus is > 0), "missingRollover", "Explicit positive modulus is required for rollover.");
        if (modulus is { } m) Rules.Require(m > 0 && start < m && end < m, "outsideRegisterRange", "Value must be below register modulus.");
        var delta = end - start + rolloverCount * (modulus ?? 0);
        Rules.Require(delta >= 0, "negativeConsumption", "Negative difference requires a recorded reset or rollover.");
        return delta * coefficient;
    }
    public static decimal AcrossReset(decimal start, decimal end, decimal beforeReset, decimal afterReset, decimal coefficient)
        => Difference(start, beforeReset, coefficient) + Difference(afterReset, end, coefficient);

    /// <summary>Split a measured interval by UTC duration. Final residual preserves total quantity exactly.</summary>
    public static IReadOnlyList<ConsumptionSlice> Split(Period period, decimal quantity, IEnumerable<DateTimeOffset> boundaries, bool alreadyEstimated = false)
    {
        Rules.NonNegative(quantity);
        var points = boundaries.Where(x => period.From < x && x < period.To).Append(period.From).Append(period.To).Distinct().Order().ToArray();
        List<ConsumptionSlice> result = []; decimal remaining = quantity;
        for (var i = 1; i < points.Length; i++)
        {
            var segment = new Period(points[i - 1], points[i]);
            var part = i == points.Length - 1 ? remaining : decimal.Round(quantity * ((decimal)segment.Ticks / period.Ticks), 12, MidpointRounding.AwayFromZero);
            // Very small quantities and many cuts can exhaust the residual before the final segment.
            part = Math.Min(remaining, part); remaining -= part;
            result.Add(new(segment, part, alreadyEstimated || points.Length > 2));
        }
        return result.AsReadOnly();
    }
    public static IReadOnlyList<ConsumptionSlice> ApplyCoefficients(Period period, decimal registerDifference, Timeline<decimal> coefficients)
    {
        _ = coefficients.At(period.From); _ = coefficients.At(period.To.AddTicks(-1));
        return Rules.Snapshot(Split(period, registerDifference, coefficients.Entries.Select(e => e.Period.From))
            .Select(s => s with { Quantity = s.Quantity * coefficients.At(s.Period.From) }));
    }
    public static decimal PrimaryTotal(PrimarySource source, decimal cumulative, decimal directVolume) => source switch
    { PrimarySource.CumulativeReadings => cumulative, PrimarySource.PeriodVolumes => directVolume, _ => throw new DomainException("invalidSource", "Unknown source.") };
}

public sealed record AllocationRecipient(Guid Id, Guid BranchId, Guid? SpaceId, decimal Weight);
public enum AllocationMethod { FixedShares, HistoricalArea }
public sealed partial class AllocationRule : AggregateRoot
{
    public Guid PointId { get; }
    public EffectivePeriod Period { get; }
    public AllocationMethod Method { get; }
    public IReadOnlyList<AllocationRecipient> Recipients { get; private set; }
    public bool Published { get; private set; }
    public string Reason { get; }
    public Guid? SupersedesId { get; }
    public AllocationRule(Guid id, Guid pointId, EffectivePeriod period, AllocationMethod method, IEnumerable<AllocationRecipient> recipients,
        string reason = "Initial allocation", Guid? supersedesId = null) : base(id)
    {
        PointId = Rules.Id(pointId); Period = period; Method = Rules.EnumValue(method); Recipients = Rules.Snapshot(recipients);
        Reason = Rules.Text(reason, 500);
        SupersedesId = supersedesId is { } prior ? Rules.Id(prior) : null;
        Rules.Require(Recipients.Count > 0 && Recipients.Select(r => r.Id).Distinct().Count() == Recipients.Count
            && Recipients.Select(r => (r.BranchId, r.SpaceId)).Distinct().Count() == Recipients.Count, "invalidRecipients", "Recipients must be unique.");
        foreach (var r in Recipients)
        {
            Rules.Id(r.Id); Rules.Id(r.BranchId);
            if (r.SpaceId is { } space) Rules.Id(space);
            Rules.NonNegative(Rules.Decimal(r.Weight));
            if (method == AllocationMethod.FixedShares) Rules.Fraction(r.Weight);
        }
        Rules.Require(!Recipients.GroupBy(r => r.BranchId).Any(g => g.Count() > 1 && g.Any(r => r.SpaceId is null)), "doubleAllocation", "Do not allocate to a whole branch and its rooms together.");
    }
    public void Publish(ChangeContext context, IReadOnlyDictionary<Guid, decimal>? areasAtStart = null)
    {
        EnsureChange(context);
        Rules.Require(!Published, "alreadyPublished", "Rule is immutable after publication.");
        var recipients = Method == AllocationMethod.HistoricalArea && areasAtStart is not null
            ? Rules.Snapshot(Recipients.Select(x => x with { Weight = areasAtStart.GetValueOrDefault(x.Id) }))
            : Recipients;
        Rules.Require(Method == AllocationMethod.FixedShares ? recipients.Sum(r => r.Weight) == 1 : recipients.All(r => r.Weight > 0),
            "incompleteAllocation", "Shares must sum to 1; historical areas must be positive.");
        Recipients = recipients;
        Published = true;
        Changed("allocationPublished", context);
    }
    public void Retire(ChangeContext context) => Archive(context);

    public IReadOnlyList<AllocationRule> ReplacePublishedInterval(EffectivePeriod replacement, ChangeContext context)
    {
        EnsureChange(context);
        Rules.Require(Published && Period.Contains(replacement), "invalidAllocationPeriod",
            "The correction must be inside the published allocation period.");
        var fragments = new List<AllocationRule>();
        if (Period.From < replacement.From) fragments.Add(Fragment(new(Period.From, replacement.From)));
        if (replacement.To is { } end && (Period.To is null || end < Period.To)) fragments.Add(Fragment(new(end, Period.To)));
        Archive(context, "allocationSuperseded");
        return fragments;
    }

    private AllocationRule Fragment(EffectivePeriod period)
    {
        var next = new AllocationRule(Guid.NewGuid(), PointId, period, Method, Recipients, Reason, Id) { Published = true };
        return next;
    }

    public IReadOnlyDictionary<Guid, MoneyBreakdown> Allocate(MoneyBreakdown money)
    {
        Rules.Require(Published, "notPublished", "Publish allocation first.");
        var net = AllocateAmount(money.Net, Recipients); var vat = AllocateAmount(money.Vat, Recipients);
        return new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, MoneyBreakdown>(net.ToDictionary(x => x.Key, x => new MoneyBreakdown(x.Value, vat[x.Key])));
    }
    public static void EnsureNoOverlap(IEnumerable<AllocationRule> rules)
    {
        foreach (var group in rules.Where(r => r.Published && !r.Archived).GroupBy(r => r.PointId))
        {
            var sorted = group.OrderBy(r => r.Period.From).ToArray();
            for (var i = 1; i < sorted.Length; i++) Rules.Require(!sorted[i - 1].Period.Overlaps(sorted[i].Period), "overlappingAllocation", "Published allocation periods must not overlap.");
        }
    }
    public static IReadOnlyDictionary<Guid, decimal> AllocateAmount(decimal amount, IReadOnlyList<AllocationRecipient> recipients)
    {
        Rules.Require(amount == MoneyBreakdown.Round(amount), "unroundedMoney", "Allocate published monetary lines only.");
        return AllocateRounded(amount, recipients, 100);
    }

    public static IReadOnlyDictionary<Guid, decimal> AllocateQuantity(decimal quantity, IReadOnlyList<AllocationRecipient> recipients) =>
        AllocateRounded(Rules.NonNegative(Rules.Decimal(quantity)), recipients, 1_000_000_000_000);

    private static IReadOnlyDictionary<Guid, decimal> AllocateRounded(decimal amount, IReadOnlyList<AllocationRecipient> recipients, long scale)
    {
        Rules.Require(recipients.Count > 0 && recipients.Select(r => r.Id).Distinct().Count() == recipients.Count && recipients.All(r => r.Weight >= 0), "invalidRecipients", "Invalid recipients.");
        // Integer rational arithmetic avoids rounding before remainders are ranked.
        static BigInteger ScaledWeight(decimal value)
        {
            var bits = decimal.GetBits(value); var scale = (bits[3] >> 16) & 255;
            var significand = (BigInteger)(uint)bits[0] | ((BigInteger)(uint)bits[1] << 32) | ((BigInteger)(uint)bits[2] << 64);
            return significand * BigInteger.Pow(10, 28 - scale);
        }
        var weights = recipients.Select(r => (r.Id, Weight: ScaledWeight(r.Weight))).ToArray();
        var total = weights.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Weight);
        Rules.Require(total > 0, "nonPositiveValue", "Total allocation weight must be positive.");
        var ticks = new BigInteger(Math.Abs(amount)) * scale + new BigInteger((Math.Abs(amount) % 1) * scale);
        var rows = weights.Select(r => (r.Id, Floor: BigInteger.DivRem(ticks * r.Weight, total, out var residual), Remainder: residual)).ToArray();
        var values = rows.ToDictionary(r => r.Id, r => r.Floor);
        var remainder = (int)(ticks - values.Values.Aggregate(BigInteger.Zero, (sum, value) => sum + value));
        foreach (var r in rows.OrderByDescending(r => r.Remainder).ThenBy(r => r.Id.ToString("D"), StringComparer.Ordinal).Take(remainder)) values[r.Id]++;
        return new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, decimal>(values.ToDictionary(x => x.Key,
            x => Math.Sign(amount) * ((decimal)(x.Value / scale) + (decimal)(x.Value % scale) / scale)));
    }
}
