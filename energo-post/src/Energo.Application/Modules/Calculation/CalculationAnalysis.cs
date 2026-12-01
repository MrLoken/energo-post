using System.Text;
using Energo.Domain.Common;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Registry;

namespace Energo.Application.Modules.Calculation;

public sealed record CalculationQuality(decimal Coverage, decimal EstimatedShare, string[] MissingReasons,
    string InputVersion, string AlgorithmVersion, DateTimeOffset CalculatedAt, string State = "fresh");
public sealed record CalculatedMetric(decimal? Value, string Unit, string? Reason, CalculationQuality Quality);
public sealed record CalculationAnalysisRow(Guid BranchId, Guid? RegionId, Guid ResourceId, DateTimeOffset From, DateTimeOffset To,
    CalculatedMetric Consumption, CalculatedMetric Cost, CalculatedMetric PerSquareMeter, CalculatedMetric PerVisitor,
    CalculatedMetric AbsoluteChange, CalculatedMetric PercentChange);
public sealed record CalculationAnalysis(CalculationAnalysisRow[] Rows, CalculationQuality Quality, string[] Warnings)
{
    public const string Algorithm = "consumption-v1";

    public static CalculationAnalysis Build(CalculationRun run, CalculationInputs inputs, ConsumptionProjectionResult projection,
        DateTimeOffset at)
    {
        var branches = inputs.Branches.ToDictionary(x => x.Id);
        var resources = inputs.Resources.ToDictionary(x => x.Id);
        var attendance = inputs.Attendance.ToLookup(x => x.BranchId, x => x.Current.Observation);
        var byCoverage = projection.Coverage.SelectMany(entry => entry.BranchIds.Select(branch => (Branch: branch, Entry: entry)))
            .ToLookup(x => (x.Branch, x.Entry.ResourceId), x => x.Entry);
        var byLine = projection.Lines.Where(x => x.IncludedInTotals).ToLookup(x => (x.BranchId, x.ResourceId));
        var quality = DescribeQuality(projection.Coverage, inputs.InputVersion, at);
        if (byCoverage.Count > 10_000)
            throw new DomainException("calculationResultTooLarge", "The calculation result exceeds 10,000 summary rows.");
        var rows = new List<CalculationAnalysisRow>(byCoverage.Count);
        foreach (var group in byCoverage.OrderBy(x => x.Key.Branch).ThenBy(x => x.Key.ResourceId))
        {
            var branchId = group.Key.Branch;
            var resource = resources[group.Key.ResourceId];
            var history = branches.TryGetValue(branchId, out var branch) ? branch.Parameters.Entries : [];
            var regionIds = history.Where(x => x.Period.From < run.Period.To && (x.Period.To is null || x.Period.To > run.Period.From))
                .Select(x => x.Value.RegionId).Distinct().ToArray();
            var lines = byLine[(branchId, resource.Id)].ToArray();
            var priced = lines.Where(x => x.Cost is not null).ToArray();
            var consuming = DescribeQuality(group, inputs.InputVersion, at);
            var costing = DescribeQuality(group, inputs.InputVersion, at, forCost: true);
            var unit = resource.BaseUnit.Symbol;
            var knownConsumption = lines.Length == 0 ? (decimal?)null : lines.Sum(x => x.Volume);
            var knownCost = priced.Length == 0 ? (decimal?)null : priced.Sum(x => x.Cost!.Gross);
            var squareMeters = history.Count == 0 ? null : Area(run.Period, history);
            var visitors = Visitors(run.Period, attendance[branchId]);
            var areaRatio = knownConsumption is { } amount ? Metrics.Ratio(amount, squareMeters) : new(null, "missingData");
            var visitorRatio = knownConsumption is { } volume ? Metrics.Ratio(volume, visitors) : new(null, "missingData");
            var regions = regionIds.Length > 0 ? regionIds : lines.Select(x => x.RegionId).Distinct().ToArray();
            rows.Add(new(branchId, regions.Length == 1 ? regions[0] : null, resource.Id, run.Period.From, run.Period.To,
                Metric(knownConsumption, unit, consuming), Metric(knownCost, "RUB", costing),
                Metric(areaRatio.Value, unit + "/m²", WithMissing(consuming, squareMeters is null, "missingArea"), areaRatio.MissingReason),
                Metric(visitorRatio.Value, unit + "/visitor", WithMissing(consuming, visitors is null, "missingVisitors"), visitorRatio.MissingReason),
                Metric(null, unit, consuming), Metric(null, "%", consuming)));
        }
        var warnings = quality.MissingReasons;
        return new(rows.ToArray(), quality, warnings);
    }

    public static CalculationQuality DescribeQuality(IEnumerable<ConsumptionCoverage> coverage, string inputVersion, DateTimeOffset at,
        bool forCost = false)
    {
        var entries = coverage.ToArray();
        var expected = entries.Sum(x => (decimal)x.ExpectedTicks);
        var covered = entries.Sum(x => (decimal)(forCost ? x.TariffTicks : x.CoveredTicks));
        var reasons = entries.SelectMany(x => x.Reasons).Distinct().Order(StringComparer.Ordinal).ToArray();
        var volume = entries.Select(x => x.ResourceId).Distinct().Count() <= 1 ? entries.Sum(x => x.Volume) : 0;
        var measuredTime = entries.Sum(x => (decimal)x.CoveredTicks);
        var estimate = volume > 0 ? entries.Sum(x => x.EstimatedVolume) / volume
            : measuredTime > 0 ? entries.Sum(x => (decimal)x.EstimatedTicks) / measuredTime : 0;
        return new(expected == 0 ? 0 : covered / expected, estimate, expected == 0 ? ["missingReadings"] : reasons,
            inputVersion, Algorithm, at);
    }

    private static CalculationQuality WithMissing(CalculationQuality quality, bool missing, string reason) =>
        missing ? quality with { MissingReasons = [.. quality.MissingReasons, reason] } : quality;

    private static CalculatedMetric Metric(decimal? value, string unit, CalculationQuality quality, string? reason = null) =>
        new(value, string.Concat(unit.EnumerateRunes().Take(40).Select(x => x.ToString())),
            value is null ? reason ?? "missingData" : null, quality);

    private static decimal? Area(Period period, IReadOnlyList<EffectiveValue<BranchParameters>> history)
    {
        if (history[0].Period.From > period.From || history[^1].Period.To is { } end && end < period.To)
            return null;
        var areas = Timeline<decimal>.Restore(history.Select(x => new EffectiveValue<decimal>(x.Period, x.Value.Area)), []);
        return Metrics.WeightedArea(period, areas);
    }

    private static decimal? Visitors(Period period, IEnumerable<OccupancyObservation> attendance)
    {
        long covered = 0;
        decimal visitors = 0;
        foreach (var observation in attendance)
        {
            if (period.Intersect(observation.Period) is not { } intersection) continue;
            covered += intersection.Ticks;
            visitors += observation.Visitors * ((decimal)intersection.Ticks / observation.Period.Ticks);
        }
        return covered == period.Ticks ? visitors : null;
    }
}
