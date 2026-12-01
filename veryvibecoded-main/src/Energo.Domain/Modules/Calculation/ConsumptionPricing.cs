using Energo.Domain.Common;
using Energo.Domain.Modules.Metering;

namespace Energo.Domain.Modules.Calculation;

public sealed record ConsumptionMeasurement(MeasuredConsumption Measurement, Unit Unit);
public sealed record AssignedConsumptionTariff(Guid TariffId, EffectivePeriod Period, TariffRate Rate, Unit Unit);
public sealed record PricedConsumption(Period Period, decimal Quantity, decimal EstimatedQuantity, long EstimatedTicks,
    IReadOnlyList<Guid> ObservationIds, Guid? TariffId, MoneyBreakdown? Cost)
{
    public decimal EstimatedShare => Quantity == 0 ? (decimal)EstimatedTicks / Period.Ticks : EstimatedQuantity / Quantity;
}

public static class ConsumptionPricing
{
    public static IReadOnlyList<PricedConsumption> Calculate(Period period, Timeline<PrimarySource> sources,
        Guid resourceId, string zone, Unit reportingUnit, IEnumerable<ConsumptionMeasurement> measurements,
        IEnumerable<AssignedConsumptionTariff> assignments, IEnumerable<DateTimeOffset> additionalBoundaries)
    {
        var tariffs = assignments.Where(x => x.Period.From < period.To && (x.Period.To is null || period.From < x.Period.To))
            .OrderBy(x => x.Period.From).ToArray();
        for (var index = 0; index < tariffs.Length; index++)
        {
            var tariff = tariffs[index];
            Rules.Require(tariff.Rate.ResourceId == resourceId && tariff.Rate.Zone == zone
                && tariff.Rate.UnitId == tariff.Unit.Id && tariff.Unit.Dimension == reportingUnit.Dimension,
                "tariffMismatch", "The tariff must match the resource, zone and unit dimension.");
            Rules.Require(index == 0 || !tariffs[index - 1].Period.Overlaps(tariff.Period),
                "overlappingTariffs", "Ambiguous tariff coverage.");
        }

        var normalized = measurements.Where(x => x.Measurement.Period.Overlaps(period))
            .Select(x => x.Measurement with { Quantity = x.Unit.ConvertTo(x.Measurement.Quantity, reportingUnit) }).ToArray();
        var boundaries = additionalBoundaries.Concat(Boundaries(tariffs.Select(x => x.Period)))
            .Concat(Boundaries(sources.Entries.Select(x => x.Period))).ToHashSet();
        foreach (var measurement in normalized)
        {
            if (measurement.Coefficient is { } coefficient)
                boundaries.UnionWith(Boundaries(coefficient.Entries.Select(x => x.Period)));
        }
        var selected = PrimaryConsumption.Select(period, sources, normalized, boundaries);

        var result = new List<PricedConsumption>(selected.Count);
        var tariffIndex = 0;
        foreach (var group in GroupAdjacent(selected, boundaries))
        {
            var interval = new Period(group[0].Period.From, group[^1].Period.To);
            while (tariffIndex < tariffs.Length && tariffs[tariffIndex].Period.To is { } end && end <= interval.From)
                tariffIndex++;
            var tariff = tariffIndex < tariffs.Length && tariffs[tariffIndex].Period.Contains(interval.From)
                ? tariffs[tariffIndex] : null;
            var quantity = group.Sum(x => x.Quantity);
            var estimated = group.Where(x => x.Estimated);
            var observations = Rules.Snapshot(group.SelectMany(x => x.ObservationIds).Distinct());
            var cost = tariff?.Rate.Calculate(reportingUnit.ConvertTo(quantity, tariff.Unit));
            result.Add(new(interval, quantity, estimated.Sum(x => x.Quantity), estimated.Sum(x => x.Period.Ticks),
                observations, tariff?.TariffId, cost));
        }

        return result.AsReadOnly();
    }

    private static IEnumerable<DateTimeOffset> Boundaries(IEnumerable<EffectivePeriod> periods) =>
        periods.SelectMany(x => x.To is { } end ? new[] { x.From, end } : [x.From]);

    private static IEnumerable<IReadOnlyList<SelectedConsumption>> GroupAdjacent(IEnumerable<SelectedConsumption> slices,
        IReadOnlySet<DateTimeOffset> boundaries)
    {
        List<SelectedConsumption> group = [];
        foreach (var slice in slices)
        {
            if (group.Count > 0 && (group[^1].Period.To != slice.Period.From || boundaries.Contains(slice.Period.From)))
            {
                yield return group;
                group = [];
            }
            group.Add(slice);
        }
        if (group.Count > 0)
            yield return group;
    }
}
