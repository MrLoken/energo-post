using Energo.Domain.Modules.Maintenance;
using Energo.Domain.Modules.Exchange;
using Energo.Domain.Modules.Analytics;
using Energo.Domain.Modules.Access;
using Xunit;
using static Energo.Domain.Tests.TestData;
namespace Energo.Domain.Tests;

public sealed class OperationsTests
{
    [Fact] public void Work_requires_checklist_and_independent_acceptance()
    {
        var work = new WorkOrder(Guid.NewGuid(), Actor, Other, "Meter verification", Actor, T, [new(Other, "Attach certificate", true, false)]);
        work.Start(Change(work)); Error("incompleteChecklist", () => work.Submit(100, [], Change(work)));
        work.Check(Other, true, Change(work)); work.Submit(100, [], Change(work));
        Error("separationOfDuties", () => work.Accept(Change(work))); work.Return(Change(work, Other)); Assert.Equal(WorkState.InProgress, work.State);
        work.Submit(100, [], Change(work)); work.Accept(Change(work, Other)); Assert.False(work.IsOverdue(T.AddYears(10)));
        Error("invalidState", () => work.Reschedule(T, Change(work)));
    }
    [Fact] public void Failed_work_submission_does_not_change_state()
    { var work = new WorkOrder(Guid.NewGuid(), Actor, Other, "Cleaning", Actor, T, []); work.Start(Change(work)); Error("negativeValue", () => work.Submit(-1, [], Change(work))); Assert.Equal(WorkState.InProgress, work.State); }
    [Fact] public void Monthly_recurrence_uses_last_day_and_handles_leap_year()
    {
        var recurrence = new Recurrence(new(2024, 1, 31), null, new(10, 0), "Europe/Moscow", RecurrenceFrequency.Months, 1);
        var rows = recurrence.Generate(Actor, new(2024, 1, 1), new(2024, 3, 31));
        Assert.Equal(new DateOnly[] { new(2024, 1, 31), new(2024, 2, 29), new(2024, 3, 31) }, rows.Select(r => r.LocalDate));
        Assert.Equal(rows.Select(r => r.Key), recurrence.Generate(Actor, new(2024, 1, 1), new(2024, 3, 31)).Select(r => r.Key));
    }
    [Fact] public void Dst_gap_and_overlap_have_deterministic_resolution()
    {
        var spring = new Recurrence(new(2026, 3, 29), new(2026, 3, 29), new(2, 30), "Europe/Berlin", RecurrenceFrequency.Days, 1);
        Assert.Equal(new DateTimeOffset(2026, 3, 29, 1, 0, 0, TimeSpan.Zero), spring.Generate(Actor, new(2026, 3, 29), new(2026, 3, 29))[0].DueAt);
        var autumn = new Recurrence(new(2026, 10, 25), null, new(2, 30), "Europe/Berlin", RecurrenceFrequency.Days, 1);
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero), autumn.Generate(Actor, new(2026, 10, 25), new(2026, 10, 25))[0].DueAt);
    }
    [Fact] public void Recurrence_exclusions_are_respected()
    { var recurrence = new Recurrence(new(2026, 1, 1), null, new(10, 0), "UTC", RecurrenceFrequency.Days, 1, exceptions: [new(2026, 1, 2)]); Assert.Equal(2, recurrence.Generate(Actor, new(2026, 1, 1), new(2026, 1, 3)).Count); }
    [Fact] public void Import_commit_rechecks_preview_version_and_requires_explicit_partial_mode()
    {
        var batch = new ImportBatch(Guid.NewGuid(), Actor); batch.Map(Change(batch)); var preview = Guid.NewGuid();
        batch.Preview(preview, 5, [new(1, true, null), new(2, false, "invalidDecimal")], Change(batch));
        Error("staleImportPreview", () => batch.Commit(preview, 6, ImportMode.ValidRowsOnly, Change(batch)));
        Error("invalidImportRows", () => batch.Commit(preview, 5, ImportMode.Atomic, Change(batch)));
        batch.Commit(preview, 5, ImportMode.ValidRowsOnly, Change(batch)); Assert.Equal(new[] { 1 }, batch.CommittedRows);
        Error("staleImportPreview", () => batch.Commit(preview, 5, ImportMode.ValidRowsOnly, Change(batch)));
    }
    [Fact] public void Job_progress_is_monotonic_and_terminal_states_are_final()
    {
        var job = new BackgroundJob(Guid.NewGuid(), Actor, true); job.Start(Change(job)); job.ReportProgress(50, Change(job));
        Error("invalidProgress", () => job.ReportProgress(20, Change(job))); Error("invalidProgress", () => job.ReportProgress(100, Change(job)));
        job.Succeed(Other, Change(job)); Assert.Equal(100, job.Progress); Error("jobNotCancellable", () => job.Cancel(Change(job)));
    }
    [Fact] public void Quarantined_or_rejected_file_cannot_be_used()
    {
        var file = new StoredFile(Guid.NewGuid(), Actor, Other, "meter.png", "image/png", 100);
        Error("fileNotReady", file.RequireUsable); file.CompleteInspection(false, true, Change(file)); Error("fileNotReady", file.RequireUsable);
    }
    [Fact] public void Permission_and_scope_are_not_cross_producted()
    {
        var regionA = Guid.NewGuid(); var regionB = Guid.NewGuid();
        PermissionGrant[] grants = [new("read", AccessScope.Region(regionA)), new("write", AccessScope.Region(regionB))];
        Assert.True(AccessPolicy.Allows(grants, "read", new(Actor, regionA))); Assert.False(AccessPolicy.Allows(grants, "write", new(Actor, regionA)));
        Assert.False(AccessPolicy.AllowsShared(grants, "read", [new(Actor, regionA), new(Other, regionB)]));
    }
    [Fact] public void Inadequate_history_is_not_reported_as_no_anomalies()
    { Assert.Equal(AnomalyVerdict.InsufficientData, AnomalyRules.ConsumptionSpike(100, [10, 10], 1).Verdict); Assert.Equal(AnomalyVerdict.Detected, AnomalyRules.ConsumptionSpike(100, [10, 10, 10], 1).Verdict); }
    [Fact] public void Spike_uses_the_median_of_the_configured_number_of_recent_comparable_months()
    {
        var result = AnomalyRules.ConsumptionSpike(25, [0, 10, 11, 200], .9m);
        Assert.Equal(AnomalyVerdict.Detected, result.Verdict);
        Assert.Equal(11m, result.Baseline);
        var equal = AnomalyRules.ConsumptionSpike(30, [100, 10, 30], 1, minimumHistoryPeriods: 2);
        Assert.Equal(20m, equal.Baseline);
        Assert.Equal(AnomalyVerdict.NotDetected, equal.Verdict);
        Assert.Equal(AnomalyVerdict.InsufficientData, AnomalyRules.ConsumptionSpike(25, [10, 11, 200], .89m).Verdict);
        var zero = AnomalyRules.ConsumptionSpike(1, [0], 1, minimumHistoryPeriods: 1);
        Assert.Equal(AnomalyVerdict.Detected, zero.Verdict);
        Assert.Contains("median is zero", zero.Reason);
    }
    [Fact] public void Lighting_savings_are_reproducible()
    { Assert.Equal(9600, SavingEstimate.Lighting(100, 60, 20, 400, 6)); Assert.Equal(0, SavingEstimate.Excess(90, 100, 6)); }
    [Fact] public void Forecast_refuses_insufficient_history_and_scenario_does_not_mutate_baseline()
    {
        Error("insufficientHistory", () => Forecasting.Calculate(Actor, ForecastMethod.LinearTrend, [], 3));
        var history = Enumerable.Range(0, 6).Select(i => new MonthlyObservation(new DateOnly(2026, 1, 1).AddMonths(i), 100 + i * 10)).ToArray();
        var result = Forecasting.Calculate(Actor, ForecastMethod.LinearTrend, history, 1); Assert.Equal(160, result.Points[0].Expected);
        var scenario = ScenarioModel.Evaluate(Actor, 100, 6, -.1m, 0); Assert.Equal(600, scenario.BaselineCost); Assert.Equal(540, scenario.ScenarioCost);
    }
}
