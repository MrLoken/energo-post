using Energo.Domain.Common;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;
using Xunit;
using static Energo.Domain.Tests.TestData;
namespace Energo.Domain.Tests;

public sealed class MeteringTests
{
    private static Reading Reading(bool suspicious = false) => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), T, new(T, null), 100, ObservationSource.Manual, Actor, T, suspicious);
    [Fact] public void Pending_correction_does_not_displace_accepted_value()
    {
        var reading = Reading(); reading.Correct(999, ObservationSource.Manual, true, false, Change(reading));
        Assert.Equal(100, reading.Active!.Value); Assert.Equal(2, reading.Revisions.Count);
        reading.Reject(Change(reading, Other)); Assert.Equal(100, reading.Active.Value);
    }
    [Fact] public void A_new_pending_revision_supersedes_the_pending_candidate_only()
    {
        var reading = Reading();
        reading.Correct(700, ObservationSource.Manual, true, false, Change(reading));
        var firstCandidate = reading.Revisions[1];
        reading.CorrectAt(T, 600, ObservationSource.Manual, true, false, Change(reading), targetRevision: 2);
        var secondCandidate = reading.Revisions[2];

        Assert.Equal(100, reading.Active!.Value);
        Assert.Equal(ObservationState.Superseded, reading.Revisions[1].State);
        Assert.Equal(2, secondCandidate.Replaces);
        Assert.NotEqual(firstCandidate.Id, secondCandidate.Id);
        Error("separationOfDuties", () => reading.Reject(Change(reading)));
        reading.Reject(Change(reading, Other));
        Assert.Equal(100, reading.Active.Value);
    }

    [Fact] public void Confirmation_requires_other_actor_and_valid_chain()
    {
        var reading = Reading(); reading.Correct(150, ObservationSource.Import, true, false, Change(reading));
        Error("separationOfDuties", () => reading.Confirm(false, true, Change(reading)));
        Error("invalidReadingChain", () => reading.Confirm(false, false, Change(reading, Other)));
        reading.Confirm(false, true, Change(reading, Other));
        Assert.Equal(150, reading.Active!.Value); Assert.Equal(ObservationState.Superseded, reading.Revisions[0].State);
    }
    [Fact] public void Concurrent_correction_fails_without_mutation()
    {
        var reading = Reading(); var stale = Change(reading); reading.Correct(120, ObservationSource.Manual, false, false, stale);
        Error("versionConflict", () => reading.Correct(130, ObservationSource.Manual, false, false, stale)); Assert.Equal(120, reading.Active!.Value);
    }
    [Fact] public void Invalid_value_does_not_supersede_previous_revision()
    { var reading = Reading(); Error("negativeValue", () => reading.Correct(-1, ObservationSource.Manual, false, false, Change(reading))); Assert.Single(reading.Revisions); }
    [Fact] public void Closing_boundary_is_valid_but_future_reading_is_not()
    {
        _ = new Reading(Guid.NewGuid(), Actor, Other, T.AddDays(1), new(T, T.AddDays(1)), 10, ObservationSource.Manual, Actor, T.AddDays(1), false);
        Error("futureReading", () => new Reading(Guid.NewGuid(), Actor, Other, T.AddMinutes(6), new(T, null), 10, ObservationSource.Manual, Actor, T, false));
    }
    [Fact] public void Replacement_installations_can_touch_without_overlap()
    {
        var point = Guid.NewGuid(); var register = Guid.NewGuid(); var a = new Installation(Guid.NewGuid(), Actor, point, T, 1, new Dictionary<Guid, decimal> { [register] = 100 });
        a.Remove(T.AddDays(1), new Dictionary<Guid, decimal> { [register] = 150 }, Change(a));
        var b = new Installation(Guid.NewGuid(), Other, point, T.AddDays(1), 1, new Dictionary<Guid, decimal> { [register] = 0 });
        Installation.EnsureNoOverlap([a, b]);
        var overlapping = new Installation(Guid.NewGuid(), Other, point, T.AddHours(1), 1, new Dictionary<Guid, decimal> { [register] = 0 });
        Error("overlappingInstallations", () => Installation.EnsureNoOverlap([a, overlapping]));
    }
    [Fact] public void Removal_requires_all_registers()
    {
        var installation = new Installation(Guid.NewGuid(), Actor, Other, T, 1, new Dictionary<Guid, decimal> { [Actor] = 0, [Other] = 0 });
        Error("missingRegister", () => installation.Remove(T.AddDays(1), new Dictionary<Guid, decimal> { [Actor] = 10 }, Change(installation))); Assert.Null(installation.Period.To);
    }
    [Fact] public void Reset_and_rollover_counts_are_explicit()
    { Error("invalidRolloverCount", () => new RegisterEvent(Actor, T, RegisterEventKind.Reset, 10, 0, 1)); Error("invalidRolloverCount", () => new RegisterEvent(Actor, T, RegisterEventKind.Rollover, 99, 0, 0)); }
    [Fact] public void Occupancy_overlap_is_rejected_even_when_source_differs()
    {
        var a = new OccupancyObservation(Guid.NewGuid(), Actor, new(T, T.AddDays(2)), 100, "manual", false);
        var b = new OccupancyObservation(Guid.NewGuid(), Actor, new(T.AddDays(1), T.AddDays(3)), 100, "import", false);
        Error("overlappingOccupancy", () => OccupancyObservation.EnsureNoOverlap([a, b]));
    }
    [Fact] public void Control_submeter_is_excluded_from_network_total()
    { var point = new MeteringPoint(Guid.NewGuid(), Actor, Other, PointPurpose.ControlSubmeter, [Actor], new(T, null), PrimarySource.CumulativeReadings); Assert.False(point.IncludedInNetworkTotal); }

    [Fact] public void Point_snapshot_retains_fields_and_source_history()
    {
        var fields = new Dictionary<Guid, FieldValue> { [Actor] = new TextValue("Building A") };
        var point = new MeteringPoint(Guid.NewGuid(), Actor, null, PointPurpose.Independent, [Actor],
            new(T, null), PrimarySource.CumulativeReadings, "Main supply", Other, fields);
        fields.Clear();
        point.ChangeSource(new(T.AddDays(1), T.AddDays(2)), PrimarySource.PeriodVolumes, Change(point));
        var restored = MeteringPoint.Restore(point.CaptureState());

        Assert.Equal("Main supply", restored.Name);
        Assert.Equal(Other, restored.UnitId);
        Assert.Equal(new TextValue("Building A"), restored.Fields[Actor]);
        Assert.Equal(2, restored.Version);
        Assert.Equal(PrimarySource.CumulativeReadings, restored.Source.At(T));
        Assert.Equal(PrimarySource.PeriodVolumes, restored.Source.At(T.AddDays(1)));
        Assert.Equal(PrimarySource.CumulativeReadings, restored.Source.At(T.AddDays(2)));
        Assert.Equal(PrimarySource.CumulativeReadings, Assert.Single(Assert.Single(restored.Source.History).Entries).Value);
    }

    [Fact] public void Latest_failed_verification_expires_prior_success_without_mutating_history()
    {
        var initialDue = DateOnly.FromDateTime(T.UtcDateTime);
        var meter = new Meter(Guid.NewGuid(), "serial", Actor, "Manufacturer", "Model", initialDue, []);
        var older = initialDue.AddDays(-10);
        var newer = initialDue.AddDays(-1);
        meter.Verify(older, initialDue.AddYears(1), Other, VerificationResult.Passed, Change(meter));
        meter.Verify(newer, newer, Other, VerificationResult.Failed, Change(meter));
        meter.Verify(older.AddDays(1), initialDue.AddYears(2), Other, VerificationResult.Passed, Change(meter));

        var restored = Meter.Restore(meter.CaptureState());
        Assert.Equal(newer, restored.VerificationDueOn);
        Assert.Equal(3, restored.Verifications.Count);
        Assert.Equal(VerificationResult.Failed, restored.Verifications[1].Result);
    }

    [Fact] public void Closing_installation_keeps_prior_coefficient_schedule_in_history()
    {
        var register = new RegisterDefinition(Actor, "day", 100, "Day", Other);
        var installation = new Installation(Guid.NewGuid(), Actor, Other, T, 1,
            new Dictionary<Guid, decimal> { [register.Id] = 10 }, [register]);
        installation.ChangeCoefficient(T.AddDays(2), 2, Change(installation));
        var end = T.AddDays(1);
        var close = new ChangeContext(Actor, end, installation.Version, "Closed");
        Error("outsideRegisterRange", () => installation.Remove(end, new Dictionary<Guid, decimal> { [register.Id] = 100 }, close));
        Assert.Null(installation.Period.To);
        installation.Remove(end, new Dictionary<Guid, decimal> { [register.Id] = 99 }, close);

        Assert.Equal(end, Assert.Single(installation.Coefficient.Entries).Period.To);
        Assert.Equal(2, installation.Coefficient.History[^1].Entries[^1].Value);
        Assert.Equal(99, installation.FinalValues![register.Id]);
    }

    [Fact] public void Direct_volumes_overlap_only_within_the_same_tariff_zone()
    {
        var interval = new Period(T.AddDays(-1), T);
        PeriodObservation Volume(string zone) => new(Guid.NewGuid(), Actor, Other, PeriodObservationKind.ResourceVolume,
            interval, 10, ObservationSource.Manual, false, false, Actor, T, zone);

        var day = Volume("day");
        var night = Volume("night");
        PeriodObservation.EnsureNoOverlap([day, night]);
        Error("overlappingObservations", () => PeriodObservation.EnsureNoOverlap([day, Volume("day")]));
    }
}
