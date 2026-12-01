using Energo.Domain.Common;
using Energo.Domain.Modules.Metering;

namespace Energo.Domain.Modules.Calculation;

public sealed record MeasuredConsumption(Period Period, decimal Quantity, PrimarySource Source, bool Estimated,
    IReadOnlyList<Guid> ObservationIds, Timeline<decimal>? Coefficient = null);
public sealed record SelectedConsumption(Period Period, decimal Quantity, bool Estimated, IReadOnlyList<Guid> ObservationIds);

public static class RegisterConsumption
{
    public static bool IsPhysicalInterval(Installation installation, Guid registerId,
        DateTimeOffset from, decimal fromValue, DateTimeOffset to, decimal toValue) =>
        PhysicalIncrease(installation, registerId, from, fromValue, to, toValue) is not null;

    public static decimal? PhysicalIncrease(Installation installation, Guid registerId,
        DateTimeOffset from, decimal fromValue, DateTimeOffset to, decimal toValue)
    {
        var previous = fromValue;
        decimal increase = 0;
        var modulus = installation.Registers.FirstOrDefault(x => x.Id == registerId)?.Modulus;
        foreach (var entry in installation.RegisterEvents.Where(x => x.RegisterId == registerId && from < x.At && x.At <= to)
            .OrderBy(x => x.At))
        {
            if (entry.Before < previous) return null;
            increase = Add(increase, entry.Before - previous);
            if (entry.Kind == RegisterEventKind.Rollover)
            {
                if (modulus is null) return null;
                var wrapped = entry.After - entry.Before + entry.RolloverCount * modulus.Value;
                if (wrapped < 0) return null;
                increase = Add(increase, wrapped);
            }
            previous = entry.After;
        }
        return toValue >= previous ? Add(increase, toValue - previous) : null;

        // The limit comparison only needs to know that this already exceeds any configured value.
        static decimal Add(decimal total, decimal next) => decimal.MaxValue - total < next ? decimal.MaxValue : total + next;
    }

    public static IReadOnlyList<MeasuredConsumption> BetweenReadings(Installation installation, RegisterDefinition register,
        IEnumerable<Reading> readings)
    {
        Rules.Require(installation.InitialValues.ContainsKey(register.Id), "foreignRegister",
            "The register does not belong to the installation.");
        var active = readings.Where(r => !r.Archived && r.Active is not null).OrderBy(r => r.Active!.MeasuredAt).ToArray();
        foreach (var reading in active)
        {
            MeteringTopology.ValidateReading(reading, installation);
            Rules.Require(reading.RegisterId == register.Id, "foreignRegister", "The series contains another register.");
            register.ValidateValue(reading.Active!.Value);
        }
        MeteringTopology.EnsureUniqueAcceptedReadings(active);

        var events = installation.RegisterEvents.Where(x => x.RegisterId == register.Id).OrderBy(x => x.At).ToArray();
        var result = new List<MeasuredConsumption>();
        var eventIndex = 0;
        for (var index = 1; index < active.Length; index++)
        {
            var left = active[index - 1];
            var right = active[index];
            var from = left.Active!;
            var to = right.Active!;
            var estimated = from.State == ObservationState.Estimated || to.State == ObservationState.Estimated;
            var references = Array.AsReadOnly(new[] { from.Id ?? left.Id, to.Id ?? right.Id });
            var start = from.MeasuredAt;
            var value = from.Value;
            var rolls = 0;
            while (eventIndex < events.Length && events[eventIndex].At <= from.MeasuredAt)
                eventIndex++;

            while (eventIndex < events.Length && events[eventIndex].At <= to.MeasuredAt)
            {
                var entry = events[eventIndex++];
                if (entry.Kind == RegisterEventKind.Rollover)
                {
                    rolls = checked(rolls + entry.RolloverCount);
                    continue;
                }
                AddSegment(entry.At, entry.Before, rolls);
                start = entry.At;
                value = entry.After;
                rolls = 0;
            }
            AddSegment(to.MeasuredAt, to.Value, rolls);

            void AddSegment(DateTimeOffset end, decimal endValue, int rollovers)
            {
                if (end == start) return;
                var raw = ConsumptionCalculator.Difference(value, endValue, 1, register.Modulus, rollovers);
                result.Add(new(new(start, end), raw, PrimarySource.CumulativeReadings, estimated, references,
                    installation.Coefficient));
            }
        }
        return result.AsReadOnly();
    }
}

public static class PrimaryConsumption
{
    public static IReadOnlyList<SelectedConsumption> Select(Period requested, Timeline<PrimarySource> source,
        IEnumerable<MeasuredConsumption> measurements, IEnumerable<DateTimeOffset> additionalBoundaries)
    {
        var rows = measurements.Where(x => x.Period.Overlaps(requested)).ToArray();
        foreach (var group in rows.GroupBy(x => x.Source))
        {
            var ordered = group.OrderBy(x => x.Period.From).ToArray();
            for (var i = 1; i < ordered.Length; i++)
                Rules.Require(!ordered[i - 1].Period.Overlaps(ordered[i].Period), "overlappingMeasurements",
                    "Measurements of the same source and zone cannot overlap.");
        }

        var boundaries = additionalBoundaries.Concat(source.Entries.Select(x => x.Period.From))
            .Concat(source.Entries.Select(x => x.Period.To).OfType<DateTimeOffset>())
            .Append(requested.From).Append(requested.To).Distinct().ToArray();
        var output = new List<SelectedConsumption>();
        foreach (var measurement in rows)
        {
            var cuts = measurement.Coefficient is { } coefficients
                ? boundaries.Concat(coefficients.Entries.Select(x => x.Period.From)) : boundaries;
            foreach (var slice in ConsumptionCalculator.Split(measurement.Period, measurement.Quantity, cuts, measurement.Estimated))
            {
                if (!requested.Contains(slice.Period)) continue;
                var applicable = source.Entries.SingleOrDefault(x => x.Period.Contains(slice.Period.From));
                if (applicable?.Value != measurement.Source) continue;
                var coefficient = measurement.Coefficient?.At(slice.Period.From) ?? 1m;
                output.Add(new(slice.Period, slice.Quantity * coefficient, slice.Estimated, measurement.ObservationIds));
            }
        }
        return output.OrderBy(x => x.Period.From).ToArray();
    }
}
