using Energo.Domain.Common;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;

namespace Energo.Application.Modules.Calculation;

public sealed record ConsumptionLineDraft(Guid PointId, Guid BranchId, Guid RegionId, Guid ResourceId, Guid UnitId, string Zone,
    Period Period, decimal Volume, MoneyBreakdown? Cost, Guid? TariffId, Guid? AllocationRuleId,
    IReadOnlyList<Guid> ObservationIds, decimal EstimatedShare, bool IncludedInTotals);

public sealed record ConsumptionCoverage(Guid PointId, Guid ResourceId, IReadOnlyList<Guid> BranchIds, string Zone,
    long ExpectedTicks, long CoveredTicks, long TariffTicks, decimal EstimatedVolume, decimal Volume, long EstimatedTicks,
    IReadOnlyList<string> Reasons);

public sealed record ConsumptionProjectionResult(IReadOnlyList<ConsumptionLineDraft> Lines, IReadOnlyList<ConsumptionCoverage> Coverage);

public static class ConsumptionProjection
{
    public static ConsumptionProjectionResult Calculate(CalculationInputs inputs, Guid[] branchIds, Period requested,
        CancellationToken cancellationToken, string[]? targetZones = null)
    {
        var branches = inputs.Branches.ToDictionary(x => x.Id);
        var spaces = inputs.Spaces.ToDictionary(x => x.Id);
        var resources = inputs.Resources.ToDictionary(x => x.Id);
        var units = inputs.Units.ToDictionary(x => x.Id, x => x.Conversion);
        var tariffs = inputs.Tariffs.ToDictionary(x => x.Id);
        var installations = inputs.Installations.ToLookup(x => x.PointId);
        var readings = inputs.Readings.ToLookup(x => x.RegisterId);
        var volumes = inputs.Volumes.ToLookup(x => x.OwnerId);
        var assignments = inputs.TariffAssignments.ToLookup(x => x.Assignment.PointId);
        var allocations = inputs.Allocations.ToLookup(x => x.PointId);
        var targets = branchIds.ToHashSet();
        List<ConsumptionLineDraft> lines = [];
        List<ConsumptionCoverage> coverage = [];

        foreach (var point in inputs.Points.OrderBy(x => x.Id))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var lifetime = new EffectivePeriod(point.Source.Entries[0].Period.From, point.Source.Entries[^1].Period.To);
            if (Intersect(requested, lifetime) is not { } period) continue;
            var resource = resources[point.ResourceId];
            var pointAllocations = allocations[point.Id].ToArray();
            AllocationRule.EnsureNoOverlap(pointAllocations);
            var boundaries = point.BranchIds.SelectMany(id => CalendarBoundaries(period, branches[id].Parameters))
                .Concat(AllocationBoundaries(pointAllocations, spaces)).ToArray();
            var meterMeasures = installations[point.Id].SelectMany(installation => installation.Registers.SelectMany(register =>
                RegisterConsumption.BetweenReadings(installation, register, readings[register.Id])
                    .Select(m => (register.Zone, new ConsumptionMeasurement(m, SourceUnit(register.UnitId ?? point.UnitId))))));
            var directMeasures = volumes[point.Id].Select(volume =>
            {
                var active = volume.Active!;
                return (Zone: active.Zone ?? "total", new ConsumptionMeasurement(new(active.Period, active.Value,
                    PrimarySource.PeriodVolumes, active.Estimated == true || active.State == ObservationState.Estimated,
                    [active.Id ?? volume.Id]), SourceUnit(active.UnitId ?? volume.UnitId)));
            });
            var measures = meterMeasures.Concat(directMeasures).ToLookup(x => x.Zone, x => x.Item2, StringComparer.Ordinal);
            var assigned = assignments[point.Id].Select(revision => revision.Assignment).ToLookup(x => x.Zone, StringComparer.Ordinal);
            var zones = measures.Select(x => x.Key).Concat(assigned.Select(x => x.Key))
                .Concat(installations[point.Id].SelectMany(x => x.Registers).Select(x => x.Zone))
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).DefaultIfEmpty("total");

            foreach (var zone in targetZones ?? zones)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var rates = assigned[zone].Select(assignment =>
                {
                    var tariff = tariffs[assignment.TariffId];
                    var rate = tariff.Rates.Single(x => x.ResourceId == resource.Id && x.Zone == zone);
                    return new AssignedConsumptionTariff(tariff.Id, assignment.Period, rate, SourceUnit(rate.UnitId));
                });
                var priced = ConsumptionPricing.Calculate(period, point.Source, resource.Id, zone, resource.BaseUnit,
                    measures[zone], rates, boundaries);
                var reasons = new HashSet<string>(StringComparer.Ordinal);
                var coveredTicks = priced.Sum(x => x.Period.Ticks);
                var tariffTicks = priced.Where(x => x.Cost is not null).Sum(x => x.Period.Ticks);
                if (coveredTicks < period.Ticks) reasons.Add("missingReadings");
                if (tariffTicks < coveredTicks) reasons.Add("missingTariff");

                foreach (var slice in priced)
                {
                    var quantity = Rules.Decimal(decimal.Round(slice.Quantity, 12, MidpointRounding.AwayFromZero));
                    var allocation = pointAllocations.SingleOrDefault(x => x.Period.Contains(slice.Period.From));
                    if (allocation is null)
                    {
                        if (point.BranchIds.Count == 1)
                            AddLine(point.BranchIds[0], quantity, slice.Cost);
                        else
                            reasons.Add("unallocated");
                        continue;
                    }

                    var recipients = allocation.Method == AllocationMethod.FixedShares ? allocation.Recipients
                        : allocation.Recipients.Select(x => x with { Weight = AreaAt(x, slice.Period.From, branches, spaces) ?? 0 }).ToArray();
                    if (allocation.Method == AllocationMethod.HistoricalArea && recipients.Any(x => x.Weight <= 0))
                    {
                        reasons.Add("missingArea");
                        reasons.Add("unallocated");
                        continue;
                    }
                    var quantities = AllocationRule.AllocateQuantity(quantity, recipients);
                    var net = slice.Cost is { } cost ? AllocationRule.AllocateAmount(cost.Net, recipients) : null;
                    var vat = slice.Cost is { } taxed ? AllocationRule.AllocateAmount(taxed.Vat, recipients) : null;
                    foreach (var recipientsOfBranch in recipients.GroupBy(x => x.BranchId))
                    {
                        var amount = recipientsOfBranch.Sum(x => quantities[x.Id]);
                        var money = net is null || vat is null ? null
                            : new MoneyBreakdown(recipientsOfBranch.Sum(x => net[x.Id]), recipientsOfBranch.Sum(x => vat[x.Id]));
                        AddLine(recipientsOfBranch.Key, amount, money);
                    }

                    void AddLine(Guid branchId, decimal amount, MoneyBreakdown? money)
                    {
                        if (!targets.Contains(branchId)) return;
                        var parameters = branches[branchId].Parameters.Entries.SingleOrDefault(x => x.Period.Contains(slice.Period.From));
                        if (parameters is null)
                        {
                            reasons.Add("unallocated");
                            return;
                        }
                        lines.Add(new(point.Id, branchId, parameters.Value.RegionId, resource.Id, resource.BaseUnit.Id, zone,
                            slice.Period, amount, money, slice.TariffId, allocation?.Id, slice.ObservationIds,
                            slice.EstimatedShare, point.IncludedInNetworkTotal));
                    }
                }

                if (point.IncludedInNetworkTotal)
                    coverage.Add(new(point.Id, resource.Id, point.BranchIds.Where(targets.Contains).ToArray(), zone, period.Ticks,
                        coveredTicks, tariffTicks, priced.Sum(x => x.EstimatedQuantity), priced.Sum(x => x.Quantity),
                        priced.Sum(x => x.EstimatedTicks), reasons.Order(StringComparer.Ordinal).ToArray()));
            }

            Unit SourceUnit(Guid? id) => id is null || id.Value == resource.BaseUnit.Id ? resource.BaseUnit : units[id.Value];
        }

        return new(lines.AsReadOnly(), coverage.AsReadOnly());
    }

    private static decimal? AreaAt(AllocationRecipient recipient, DateTimeOffset at, IReadOnlyDictionary<Guid, Branch> branches,
        IReadOnlyDictionary<Guid, Space> spaces) => recipient.SpaceId is { } space
        ? spaces[space].Area.Entries.SingleOrDefault(x => x.Period.Contains(at))?.Value
        : branches[recipient.BranchId].Parameters.Entries.SingleOrDefault(x => x.Period.Contains(at))?.Value.Area;

    private static IEnumerable<DateTimeOffset> AllocationBoundaries(IEnumerable<AllocationRule> allocations,
        IReadOnlyDictionary<Guid, Space> spaces)
    {
        var periods = allocations.SelectMany(rule => rule.Recipients.Select(x => x.SpaceId).OfType<Guid>()
            .SelectMany(id => spaces[id].Area.Entries.Select(x => x.Period)).Append(rule.Period));
        return periods.SelectMany(x => x.To is { } end ? new[] { x.From, end } : [x.From]);
    }

    private static IEnumerable<DateTimeOffset> CalendarBoundaries(Period requested, Timeline<BranchParameters> parameters)
    {
        foreach (var entry in parameters.Entries)
        {
            if (Intersect(requested, entry.Period) is not { } interval) continue;
            yield return interval.From;
            yield return interval.To;
            var zone = TimeZoneInfo.FindSystemTimeZoneById(entry.Value.TimeZoneId);
            var firstDate = TimeZoneInfo.ConvertTime(interval.From, zone).Date;
            var lastDate = TimeZoneInfo.ConvertTime(interval.To.AddTicks(-1), zone).Date;
            for (var date = firstDate; date < lastDate;)
            {
                date = date.AddDays(1);
                var local = date;
                while (zone.IsInvalidTime(local))
                    local = local.AddMinutes(1);
                var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
                var instant = new DateTimeOffset(local, offset).ToUniversalTime();
                if (interval.Contains(instant))
                    yield return instant;
            }
        }
    }

    private static Period? Intersect(Period requested, EffectivePeriod lifetime)
    {
        var from = requested.From > lifetime.From ? requested.From : lifetime.From;
        var to = lifetime.To is { } end && end < requested.To ? end : requested.To;
        return from < to ? new(from, to) : null;
    }
}
