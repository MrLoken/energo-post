using Energo.Domain.Common;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Metering;
using Xunit;
using static Energo.Domain.Tests.TestData;
namespace Energo.Domain.Tests;

public sealed class CalculationTests
{
    [Fact] public void Negative_difference_is_not_silently_made_positive() => Error("negativeConsumption", () => ConsumptionCalculator.Difference(100, 10, 1));
    [Fact] public void Explicit_rollover_and_reset_preserve_physical_consumption()
    {
        Assert.Equal(15, ConsumptionCalculator.Difference(990, 5, 1, 1000, 1));
        Assert.Equal(2030, ConsumptionCalculator.Difference(990, 5, 2, 1000, 2));
        Assert.Equal(30, ConsumptionCalculator.AcrossReset(100, 20, 110, 0, 1));
    }
    [Fact] public void Register_range_and_missing_modulus_are_validated()
    { Error("missingRollover", () => ConsumptionCalculator.Difference(5, 1, 1, null, 1)); Error("outsideRegisterRange", () => ConsumptionCalculator.Difference(1000, 1, 1, 1000, 1)); }
    [Fact] public void Split_preserves_quantity_and_marks_interpolation()
    {
        var slices = ConsumptionCalculator.Split(new(T, T.AddDays(3)), 1, [T.AddDays(1), T.AddDays(2), T.AddDays(2)]);
        Assert.Equal(3, slices.Count); Assert.Equal(1, slices.Sum(s => s.Quantity)); Assert.Equal(.333333333334m, slices[^1].Quantity); Assert.All(slices, s => Assert.True(s.Estimated));
    }
    [Fact] public void Coefficient_changes_split_raw_difference_before_multiplication()
    {
        var coefficients = new Timeline<decimal>(new(T, null), 1).Replace(new(T.AddDays(1), null), 2, "Ratio changed");
        var slices = ConsumptionCalculator.ApplyCoefficients(new(T, T.AddDays(2)), 100, coefficients);
        Assert.Equal(150, slices.Sum(s => s.Quantity));
    }
    [Theory][InlineData(VatMode.Included, "100", "20", "120")][InlineData(VatMode.Excluded, "120", "24", "144")][InlineData(VatMode.Exempt, "120", "0", "120")]
    public void Vat_is_consistent(VatMode mode, string net, string vat, string gross)
    {
        var rate = new TariffRate(Guid.NewGuid(), Guid.NewGuid(), "all", 12, mode, mode == VatMode.Exempt ? 0 : .2m);
        var result = rate.Calculate(10);
        Assert.Equal(decimal.Parse(net), result.Net); Assert.Equal(decimal.Parse(vat), result.Vat); Assert.Equal(decimal.Parse(gross), result.Gross);
    }
    [Fact] public void Money_rounds_halves_away_from_zero()
    { Assert.Equal(1.01m, MoneyBreakdown.Round(1.005m)); Assert.Equal(-1.01m, MoneyBreakdown.Round(-1.005m)); }
    [Theory][InlineData(1)][InlineData(-1)]
    public void Allocation_preserves_signed_cents_and_uses_stable_tiebreak(int sign)
    {
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001"); var second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        AllocationRecipient[] rows = [new(second, Other, null, .5m), new(first, Actor, null, .5m)];
        var result = AllocationRule.AllocateAmount(sign * .01m, rows);
        Assert.Equal(sign * .01m, result[first]); Assert.Equal(0, result[second]); Assert.Equal(sign * .01m, result.Values.Sum());
    }
    [Fact] public void Incomplete_allocation_cannot_publish()
    {
        var rule = new AllocationRule(Guid.NewGuid(), Guid.NewGuid(), new(T, null), AllocationMethod.FixedShares, [new(Guid.NewGuid(), Actor, null, .9m)]);
        Error("incompleteAllocation", () => rule.Publish(Change(rule))); Assert.False(rule.Published); Assert.Equal(1, rule.Version);
    }
    [Fact] public void Branch_and_its_space_cannot_both_receive_same_cost()
        => Error("doubleAllocation", () => new AllocationRule(Guid.NewGuid(), Guid.NewGuid(), new(T, null), AllocationMethod.FixedShares, [new(Guid.NewGuid(), Actor, null, .5m), new(Guid.NewGuid(), Actor, Guid.NewGuid(), .5m)]));
    [Fact] public void Area_is_time_weighted_and_old_timeline_is_unchanged()
    {
        var original = new Timeline<decimal>(new(T, null), 100); var changed = original.Replace(new(T.AddDays(10), null), 200, "Extension");
        Assert.Equal(150, Metrics.WeightedArea(new(T, T.AddDays(20)), changed)); Assert.Equal(100, original.At(T.AddDays(15))); Assert.Single(changed.History);
    }
    [Fact] public void Unknown_denominator_and_zero_base_have_explicit_reasons()
    { Assert.Equal("missingData", Metrics.Ratio(100, null).MissingReason); Assert.Equal("zeroDenominator", Metrics.PercentChange(100, 0).MissingReason); Assert.Equal(50, Metrics.PercentChange(150, 100).Value); }
    [Fact] public void Unit_conversion_cannot_convert_gas_volume_to_energy_implicitly()
    {
        var cubicMeter = new Unit(Guid.NewGuid(), "m3", Dimension.Volume, 1); var energy = new Unit(Guid.NewGuid(), "kWh", Dimension.Energy, 1);
        Error("dimensionMismatch", () => cubicMeter.ConvertTo(10, energy));
    }
    [Fact] public void Source_selection_prevents_double_counting()
    { Assert.Equal(100, ConsumptionCalculator.PrimaryTotal(PrimarySource.CumulativeReadings, 100, 110)); Assert.Equal(110, ConsumptionCalculator.PrimaryTotal(PrimarySource.PeriodVolumes, 100, 110)); }
    [Fact] public void Snapshot_cannot_publish_after_inputs_change()
    {
        var snapshot = new CalculationSnapshot(Guid.NewGuid(), new(4, "v1", T, 1, 0, []), [], []);
        Error("staleCalculation", () => snapshot.Publish(5, Change(snapshot))); Assert.False(snapshot.Published);
        snapshot.Publish(4, Change(snapshot)); Assert.True(snapshot.Published);
    }
    [Fact] public void Half_open_tariffs_can_touch_but_not_overlap()
    {
        var point = Guid.NewGuid(); var resource = Guid.NewGuid();
        var a = new TariffAssignment(Guid.NewGuid(), point, Guid.NewGuid(), resource, "all", new(T, T.AddDays(1)));
        var b = new TariffAssignment(Guid.NewGuid(), point, Guid.NewGuid(), resource, "all", new(T.AddDays(1), null));
        TariffAssignment.EnsureNoOverlap([a, b]);
        Error("overlappingTariffs", () => TariffAssignment.EnsureNoOverlap([a, new(Guid.NewGuid(), point, Guid.NewGuid(), resource, "all", new(T.AddHours(1), null))]));
    }

    [Fact] public void Tariff_correction_carries_forward_both_unchanged_fragments()
    {
        var original = new TariffAssignmentRevision(new(Guid.NewGuid(), Actor, Other, Guid.NewGuid(), "day", new(T, null)), "Original");
        var fragments = original.Correct(new(T.AddDays(1), T.AddDays(3)), Change(original));

        Assert.True(original.Archived);
        Assert.Equal(2, original.Version);
        Assert.Collection(fragments,
            first => Assert.Equal(new EffectivePeriod(T, T.AddDays(1)), first.Assignment.Period),
            second => Assert.Equal(new EffectivePeriod(T.AddDays(3), null), second.Assignment.Period));
        Assert.All(fragments, fragment =>
        {
            Assert.Equal(original.Id, fragment.SupersedesId);
            Assert.Equal(original.Assignment.TariffId, fragment.Assignment.TariffId);
        });
    }

    [Fact] public void Publishing_area_allocation_validates_history_before_changing_weights()
    {
        var rule = new AllocationRule(Guid.NewGuid(), Actor, new(T, null), AllocationMethod.HistoricalArea,
            [new(Actor, Actor, null, 0), new(Other, Other, null, 0)]);
        Error("incompleteAllocation", () => rule.Publish(Change(rule), new Dictionary<Guid, decimal> { [Actor] = 25 }));
        Assert.False(rule.Published);
        Assert.All(rule.Recipients, recipient => Assert.Equal(0, recipient.Weight));

        rule.Publish(Change(rule), new Dictionary<Guid, decimal> { [Actor] = 25, [Other] = 75 });
        var split = rule.Allocate(new MoneyBreakdown(100, 20));
        Assert.Equal(new MoneyBreakdown(25, 5), split[Actor]);
        Assert.Equal(new MoneyBreakdown(75, 15), split[Other]);
    }

    [Fact] public void Register_series_handles_rollover_and_reset_without_crossing_installations()
    {
        var register = new RegisterDefinition(Guid.NewGuid(), "total", 10000);
        var installation = new Installation(Guid.NewGuid(), Actor, Other, T, 2,
            new Dictionary<Guid, decimal> { [register.Id] = 9990 }, [register]);
        installation.RecordEvent(new(register.Id, T.AddHours(1), RegisterEventKind.Rollover, 9999, 0, 1), Change(installation));
        installation.RecordEvent(new(register.Id, T.AddHours(3), RegisterEventKind.Reset, 25, 5, 0), Change(installation));
        Reading Read(int hour, decimal value) => new(Guid.NewGuid(), installation.Id, register.Id, T.AddHours(hour),
            installation.Period, value, ObservationSource.Manual, Actor, T.AddHours(hour), false);
        var start = Read(0, 9990);
        var afterRollover = Read(2, 15);
        var last = Read(4, 15);

        Assert.Equal(45m, RegisterConsumption.PhysicalIncrease(installation, register.Id, T, 9990, T.AddHours(4), 15));
        var raw = RegisterConsumption.BetweenReadings(installation, register, [start, afterRollover, last]);
        Assert.Equal(new decimal[] { 25, 10, 10 }, raw.Select(x => x.Quantity));
        Assert.Equal(new[] { start.Id, afterRollover.Id }, raw[0].ObservationIds);
        var actual = PrimaryConsumption.Select(new(T, T.AddHours(4)),
            new(new(T, null), PrimarySource.CumulativeReadings), raw, []);
        Assert.Equal(new decimal[] { 50, 20, 20 }, actual.Select(x => x.Quantity));
    }

    [Fact] public void Source_selection_splits_by_time_and_keeps_missing_segments_missing()
    {
        var period = new Period(T, T.AddDays(30));
        var sources = new Timeline<PrimarySource>(new(T, null), PrimarySource.CumulativeReadings)
            .Replace(new(T.AddDays(10), T.AddDays(20)), PrimarySource.PeriodVolumes, "Direct only");
        var coefficient = new Timeline<decimal>(new(T, null), 2m).Replace(new(T.AddDays(20), null), 3, "New coefficient");
        var measurement = new MeasuredConsumption(period, 120, PrimarySource.CumulativeReadings, false, [Actor], coefficient);

        var measured = PrimaryConsumption.Select(period, sources, [measurement], []);
        Assert.Equal(new decimal[] { 80, 120 }, measured.Select(x => x.Quantity));
        Assert.Equal(new[] { T, T.AddDays(20) }, measured.Select(x => x.Period.From));
        Assert.All(measured, x => Assert.True(x.Estimated));

        var direct = new MeasuredConsumption(new(T.AddDays(10), T.AddDays(20)), 15, PrimarySource.PeriodVolumes, false, [Other]);
        var withDirect = PrimaryConsumption.Select(period, sources, [measurement, direct], []);
        Assert.Equal(new decimal[] { 80, 15, 120 }, withDirect.Select(x => x.Quantity));
        Assert.False(withDirect[1].Estimated);
    }

    [Fact]
    public void Pricing_applies_tariff_unit_and_VAT_and_keeps_known_unpriced_quantity()
    {
        var kwh = new Unit(Actor, "kWh", Dimension.Energy, 1);
        var mwh = new Unit(Other, "MWh", Dimension.Energy, 1000);
        var resource = Guid.NewGuid();
        var tariffId = Guid.NewGuid();
        var period = new Period(T, T.AddDays(2));
        var measurement = new ConsumptionMeasurement(new(period, 2, PrimarySource.PeriodVolumes, false, [Actor]), mwh);
        var tariff = new AssignedConsumptionTariff(tariffId, new(T, T.AddDays(1)),
            new(resource, mwh.Id, "day", 12m, VatMode.Included, .2m), mwh);

        var rows = ConsumptionPricing.Calculate(period, new(new(T, null), PrimarySource.PeriodVolumes),
            resource, "day", kwh, [measurement], [tariff], []);

        Assert.Equal(new decimal[] { 1000, 1000 }, rows.Select(x => x.Quantity));
        Assert.Equal(tariffId, rows[0].TariffId);
        Assert.Equal(new MoneyBreakdown(10, 2), rows[0].Cost);
        Assert.Null(rows[1].TariffId);
        Assert.Null(rows[1].Cost);
        Assert.All(rows, row =>
        {
            Assert.Equal(1m, row.EstimatedShare);
            Assert.Equal(new[] { Actor }, row.ObservationIds);
        });
    }

    [Fact]
    public void Pricing_does_not_replace_missing_primary_source_or_split_at_irrelevant_tariff_dates()
    {
        var kwh = new Unit(Actor, "kWh", Dimension.Energy, 1);
        var resource = Guid.NewGuid();
        var period = new Period(T, T.AddDays(3));
        var source = new Timeline<PrimarySource>(new(T, null), PrimarySource.CumulativeReadings)
            .Replace(new(T.AddDays(1), T.AddDays(2)), PrimarySource.PeriodVolumes, "Use direct volume");
        var measurement = new ConsumptionMeasurement(new(period, 30, PrimarySource.CumulativeReadings, false, [Actor]), kwh);
        var tariff = new AssignedConsumptionTariff(Guid.NewGuid(), new(T.AddDays(3), null),
            new(resource, kwh.Id, "day", 12, VatMode.Exempt, 0), kwh);

        var rows = ConsumptionPricing.Calculate(period, source, resource, "day", kwh, [measurement], [tariff], []);

        Assert.Equal(new[] { T, T.AddDays(2) }, rows.Select(x => x.Period.From));
        Assert.Equal(new decimal[] { 10, 10 }, rows.Select(x => x.Quantity));
        Assert.All(rows, row => Assert.Null(row.Cost));
    }

    [Fact]
    public void Pricing_rounds_each_homogeneous_line_once_and_preserves_evidence_and_estimates()
    {
        var kwh = new Unit(Actor, "kWh", Dimension.Energy, 1);
        var resource = Guid.NewGuid();
        var period = new Period(T, T.AddDays(1).AddHours(1));
        var dayBoundary = T.AddDays(1);
        var tariff = new AssignedConsumptionTariff(Guid.NewGuid(), new(T, null),
            new(resource, kwh.Id, "day", .004m, VatMode.Exempt, 0), kwh);
        ConsumptionMeasurement[] measurements =
        [
            new(new(new(T, T.AddHours(1)), 1, PrimarySource.CumulativeReadings, true, [Actor, Other]), kwh),
            new(new(new(T.AddHours(1), dayBoundary), 1, PrimarySource.CumulativeReadings, false, [Other]), kwh),
            new(new(new(dayBoundary, period.To), 1, PrimarySource.CumulativeReadings, false, [Other]), kwh)
        ];

        var rows = ConsumptionPricing.Calculate(period, new(new(T, null), PrimarySource.CumulativeReadings),
            resource, "day", kwh, measurements, [tariff], [dayBoundary]);

        Assert.Collection(rows, first =>
        {
            Assert.Equal(new Period(T, dayBoundary), first.Period);
            Assert.Equal(.01m, first.Cost!.Gross);
            Assert.Equal(.5m, first.EstimatedShare);
            Assert.Equal(new[] { Actor, Other }, first.ObservationIds);
        }, second =>
        {
            Assert.Equal(new Period(dayBoundary, period.To), second.Period);
            Assert.Equal(0, second.Cost!.Gross);
            Assert.Equal(0, second.EstimatedShare);
        });
    }
}
