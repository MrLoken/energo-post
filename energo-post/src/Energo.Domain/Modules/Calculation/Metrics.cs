using Energo.Domain.Common;
namespace Energo.Domain.Modules.Calculation;

public sealed record Metric(decimal? Value, string? MissingReason);
public static class Metrics
{
    public static Metric Ratio(decimal numerator, decimal? denominator) => denominator switch
    { null => new(null, "missingData"), 0 => new(null, "zeroDenominator"), < 0 => throw new DomainException("negativeDenominator", "Denominator cannot be negative."), _ => new(numerator / denominator, null) };
    public static Metric PercentChange(decimal current, decimal? previous) => previous is null ? new(null, "missingData") : Ratio((current - previous.Value) * 100, previous);
    public static decimal WeightedArea(Period period, Timeline<decimal> area)
    {
        _ = area.At(period.From); _ = area.At(period.To.AddTicks(-1));
        decimal total = 0;
        foreach (var entry in area.Entries)
        {
            var from = entry.Period.From > period.From ? entry.Period.From : period.From;
            var to = entry.Period.To is { } end && end < period.To ? end : period.To;
            if (from < to) total += Rules.Positive(entry.Value) * ((decimal)(to - from).Ticks / period.Ticks);
        }
        return total;
    }
}
public sealed record CalculationProvenance
{
    public long InputVersion { get; }
    public string AlgorithmVersion { get; }
    public DateTimeOffset CalculatedAt { get; }
    public decimal Coverage { get; }
    public decimal EstimatedFraction { get; }
    public IReadOnlyList<string> IncompletenessReasons { get; }
    public CalculationProvenance(long inputVersion, string algorithmVersion, DateTimeOffset calculatedAt, decimal coverage, decimal estimatedFraction, IEnumerable<string> reasons)
    {
        Rules.Require(inputVersion > 0, "invalidVersion", "Input version must be positive."); InputVersion = inputVersion;
        AlgorithmVersion = Rules.Text(algorithmVersion); CalculatedAt = calculatedAt.ToUniversalTime(); Coverage = Rules.Fraction(coverage);
        EstimatedFraction = Rules.Fraction(estimatedFraction); IncompletenessReasons = Rules.Snapshot(reasons.Select(x => Rules.Text(x)));
        Rules.Require(coverage == 1 || IncompletenessReasons.Count > 0, "missingQualityReason", "Incomplete data requires an explanation.");
    }
}
public sealed partial class CalculationSnapshot : AggregateRoot
{
    public CalculationProvenance Provenance { get; }
    public IReadOnlyList<ConsumptionSlice> Consumption { get; }
    public IReadOnlyList<MoneyBreakdown> Costs { get; }
    public bool Published { get; private set; }
    public CalculationSnapshot(Guid id, CalculationProvenance provenance, IEnumerable<ConsumptionSlice> consumption, IEnumerable<MoneyBreakdown> costs) : base(id)
    { Provenance = provenance; Consumption = Rules.Snapshot(consumption); Costs = Rules.Snapshot(costs); }
    public void Publish(long currentInputVersion, ChangeContext context)
    {
        EnsureChange(context); Rules.Require(!Published && currentInputVersion == Provenance.InputVersion, "staleCalculation", "Publish only a complete snapshot of the current input version.");
        Published = true; Changed("calculationPublished", context);
    }
}
