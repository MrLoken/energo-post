using Energo.Domain.Common;
namespace Energo.Domain.Modules.Calculation;

public sealed record EffectiveTariff(Period Period, TariffRate Rate);
public sealed record CostLine(Period Period, decimal Quantity, bool Estimated, MoneyBreakdown? Cost, string? MissingReason);
public sealed record CostResult(IReadOnlyList<CostLine> Lines, MoneyBreakdown KnownCost, decimal CostCoverage);
public static class CostCalculation
{
    public static CostResult Calculate(ConsumptionSlice consumption, Guid resourceId, Guid unitId, string zone, IEnumerable<EffectiveTariff> tariffs)
    {
        Rules.NonNegative(consumption.Quantity);
        var list = tariffs.OrderBy(t => t.Period.From).ToArray();
        foreach (var tariff in list) Rules.Require(tariff.Rate.ResourceId == resourceId && tariff.Rate.UnitId == unitId && tariff.Rate.Zone == zone, "tariffMismatch", "Tariff resource, unit and zone must match consumption.");
        for (var i = 1; i < list.Length; i++) Rules.Require(!list[i - 1].Period.Overlaps(list[i].Period), "overlappingTariffs", "Ambiguous tariff coverage.");
        var slices = ConsumptionCalculator.Split(consumption.Period, consumption.Quantity, list.SelectMany(t => new[] { t.Period.From, t.Period.To }), consumption.Estimated);
        List<CostLine> lines = []; long coveredTicks = 0;
        foreach (var slice in slices)
        {
            var tariff = list.SingleOrDefault(t => t.Period.Contains(slice.Period));
            lines.Add(new(slice.Period, slice.Quantity, slice.Estimated, tariff?.Rate.Calculate(slice.Quantity), tariff is null ? "missingTariff" : null));
            if (tariff is not null) coveredTicks += slice.Period.Ticks;
        }
        return new(lines.AsReadOnly(), new(lines.Sum(l => l.Cost?.Net ?? 0), lines.Sum(l => l.Cost?.Vat ?? 0)), (decimal)coveredTicks / consumption.Period.Ticks);
    }
}
