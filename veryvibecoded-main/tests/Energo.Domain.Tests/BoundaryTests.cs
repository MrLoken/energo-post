using Energo.Domain.Common;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Analytics;
using Energo.Domain.Modules.Automation;
using Energo.Domain.Modules.Exchange;
using Energo.Domain.Modules.Registry;
using Xunit;
using static Energo.Domain.Tests.TestData;
namespace Energo.Domain.Tests;

public sealed class BoundaryTests
{
    [Fact] public void Large_quantities_are_split_without_tick_multiplication_overflow()
    {
        var slices = ConsumptionCalculator.Split(new(T, T.AddYears(1)), 999_999_999_999_999m, [T.AddMonths(6)]);
        Assert.Equal(999_999_999_999_999m, slices.Sum(x => x.Quantity));
    }
    [Fact] public void Weighted_allocation_uses_exact_rational_remainders()
    {
        AllocationRecipient[] recipients = [new(Actor, Actor, null, 1), new(Other, Other, null, 2)];
        var allocation = AllocationRule.AllocateAmount(.03m, recipients);
        Assert.Equal(.01m, allocation[Actor]); Assert.Equal(.02m, allocation[Other]);
        var large = AllocationRule.AllocateAmount(999_999_999_999_999.99m, recipients);
        Assert.Equal(999_999_999_999_999.99m, large.Values.Sum());
    }
    [Fact] public void Missing_tariff_preserves_known_cost_and_coverage()
    {
        var rate = new TariffRate(Actor, Other, "all", 6, VatMode.Exempt, 0);
        var result = CostCalculation.Calculate(new(new(T, T.AddDays(2)), 100, false), Actor, Other, "all", [new(new(T, T.AddDays(1)), rate)]);
        Assert.Equal(300, result.KnownCost.Gross); Assert.Equal(.5m, result.CostCoverage); Assert.Equal("missingTariff", result.Lines[1].MissingReason); Assert.Null(result.Lines[1].Cost);
    }
    [Fact] public void Tariff_change_at_midpoint_prices_each_interpolated_slice()
    {
        var a = new TariffRate(Actor, Other, "all", 6, VatMode.Exempt, 0); var b = new TariffRate(Actor, Other, "all", 8, VatMode.Exempt, 0);
        var result = CostCalculation.Calculate(new(new(T, T.AddDays(2)), 100, false), Actor, Other, "all", [new(new(T, T.AddDays(1)), a), new(new(T.AddDays(1), T.AddDays(2)), b)]);
        Assert.Equal(700, result.KnownCost.Gross); Assert.Equal(1, result.CostCoverage); Assert.All(result.Lines, x => Assert.True(x.Estimated));
    }
    [Fact] public void Pending_timestamp_correction_preserves_current_accepted_instant()
    {
        var reading = new Reading(Guid.NewGuid(), Actor, Other, T, new(T, null), 100, ObservationSource.Manual, Actor, T, false);
        reading.CorrectAt(T.AddDays(1), 150, ObservationSource.Manual, true, false, Change(reading)); Assert.Equal(T, reading.MeasuredAt);
        reading.Confirm(false, true, Change(reading, Other)); Assert.Equal(T.AddDays(1), reading.MeasuredAt); Assert.Equal(T, reading.Revisions[0].MeasuredAt);
    }
    [Fact] public void Accepted_readings_cannot_duplicate_register_instant()
    {
        Reading Create() => new(Guid.NewGuid(), Actor, Other, T, new(T, null), 100, ObservationSource.Manual, Actor, T, false);
        Error("duplicateReading", () => MeteringTopology.EnsureUniqueAcceptedReadings([Create(), Create()]));
    }
    [Fact] public void Period_correction_requires_confirmation_and_preserves_revisions()
    {
        var observation = new PeriodObservation(Guid.NewGuid(), Actor, Other, PeriodObservationKind.ResourceVolume, new(T, T.AddDays(1)), 100, ObservationSource.Import, false, false, Actor, T.AddDays(1));
        observation.Correct(new(T, T.AddDays(2)), 200, ObservationSource.Manual, true, true, Change(observation)); Assert.Equal(100, observation.Active!.Value);
        observation.Confirm(true, Change(observation, Other)); Assert.Equal(200, observation.Active!.Value); Assert.Equal(ObservationState.Estimated, observation.Active.State);
    }
    [Fact] public void Visitor_count_cannot_be_fractional()
        => Error("fractionalVisitors", () => new PeriodObservation(Guid.NewGuid(), Actor, Other, PeriodObservationKind.Visitors, new(T, T.AddDays(1)), 1.5m, ObservationSource.Manual, false, false, Actor, T.AddDays(1)));
    [Fact] public void Metering_tree_rejects_cycles_and_implicit_independent_children()
    {
        var a = new MeteringPoint(Actor, Actor, Other, PointPurpose.ControlSubmeter, [Actor], new(T, null), PrimarySource.CumulativeReadings);
        var b = new MeteringPoint(Other, Actor, Actor, PointPurpose.ControlSubmeter, [Actor], new(T, null), PrimarySource.CumulativeReadings);
        Error("cyclicMeteringTree", () => MeteringTopology.Validate([a, b], new HashSet<Guid>()));
        var parent = new MeteringPoint(Actor, Actor, null, PointPurpose.Independent, [Actor], new(T, null), PrimarySource.CumulativeReadings);
        var child = new MeteringPoint(Other, Actor, Actor, PointPurpose.Independent, [Actor], new(T, null), PrimarySource.CumulativeReadings);
        Error("doubleCountingRisk", () => MeteringTopology.Validate([parent, child], new HashSet<Guid>()));
        MeteringTopology.Validate([parent, child], new HashSet<Guid> { Other });
    }
    [Fact] public void Workflow_migration_requires_explicit_state_mapping()
    {
        WorkflowDefinition Definition(string initial) { var d = new WorkflowDefinition(Guid.NewGuid(), Actor, [new(initial, true, false), new("done", false, true)], [new("finish", initial, "done", "approve", [])]); d.Publish(Change(d)); return d; }
        var old = Definition("draft"); var target = Definition("new"); var process = new WorkflowInstance(Guid.NewGuid(), Other, old);
        Error("missingStateMapping", () => process.Migrate(target, new Dictionary<string, string>(), Change(process))); Assert.Equal(old.Id, process.DefinitionId);
        process.Migrate(target, new Dictionary<string, string> { ["draft"] = "new" }, Change(process)); Assert.Equal("new", process.State);
    }
    [Fact] public void Mutual_exclusion_prevents_double_savings()
    {
        var estimate = new SavingEstimate(100, 200, null, new(T, T.AddDays(30)), "quantity * price", ["Stable tariffs"]);
        var a = new Recommendation(Guid.NewGuid(), Actor, Other, "Replace lighting", estimate, [Other], "lighting");
        var b = new Recommendation(Guid.NewGuid(), Actor, Other, "Reduce hours", estimate, [Other], "lighting");
        Error("mutuallyExclusiveMeasures", () => Recommendation.SumMinimumSavings([a, b]));
    }
    [Fact] public void Ocr_requires_explicit_human_review_even_with_high_confidence()
    {
        var draft = new RecognitionDraft(Guid.NewGuid(), Other, new Dictionary<string, RecognizedField> { ["value"] = new("123", .99m) }); Assert.Null(draft.ConfirmedValues);
        Error("incompleteReview", () => draft.Confirm(new Dictionary<string, string>(), Change(draft)));
        draft.Confirm(new Dictionary<string, string> { ["value"] = "124" }, Change(draft)); Assert.Equal("124", draft.ConfirmedValues!["value"]);
    }
    [Fact] public void Historical_revision_preserves_both_sides_and_rejects_outside_lifetime()
    {
        var timeline = new Timeline<decimal>(new(T, T.AddDays(10)), 100).Replace(new(T.AddDays(2), T.AddDays(5)), 200, "Correction");
        Assert.Equal(100, timeline.At(T)); Assert.Equal(200, timeline.At(T.AddDays(3))); Assert.Equal(100, timeline.At(T.AddDays(5)));
        Error("historyOutsideLifetime", () => timeline.Replace(new(T.AddDays(-1), T), 1, "Invalid"));
    }
    [Fact] public void Invalid_branch_update_is_atomic()
    {
        var branch = new Branch(Guid.NewGuid(), "101000", "Branch", new("101000", "Moscow", "Moscow", "Street", "1"), Actor, 1, new(T, null), new(Other, 100, "Europe/Moscow", []), [Actor]);
        Error("invalidId", () => branch.Update("Changed", branch.Address, Actor, [Guid.Empty], [], [], Change(branch)));
        Assert.Equal("Branch", branch.Name); Assert.Equal(1, branch.Version); Assert.Empty(branch.Events);
    }
}
