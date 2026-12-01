using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Metering;
using Energo.Domain.Common;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Exchange;
using Energo.Domain.Modules.Metering;

namespace Energo.Application.Modules.Calculation;

public sealed record CalculationInvalidationOptions(Guid? ServiceSubjectId);
public sealed record TariffAssignmentChange(string Zone, EffectivePeriod Period);
public sealed record InstallationCoefficientChange(Guid InstallationId, EffectivePeriod Period);
public sealed record CalculationInputChange(Guid PointId, Guid? RegisterId, Guid? ReadingId, DateTimeOffset[] Instants,
    Period[] Periods, EffectivePeriod? AllocationPeriod = null, TariffAssignmentChange? TariffAssignment = null,
    EffectivePeriod? SourcePeriod = null, DateTimeOffset? RegisterEventAt = null, InstallationCoefficientChange? Coefficient = null);

public interface ICalculationInvalidationEvents
{
    void Stage(CalculationInputChange change, DateTimeOffset at);
}

public sealed class CalculationInvalidations(ICalculationInvalidationEvents events, IAllocationStore allocations)
{
    public const string EventType = "calculation.inputsChanged.v1";

    public void StageReading(Installation installation, Reading reading, ObservationRevision? previous, DateTimeOffset at)
    {
        var next = reading.Active;
        if (next is null || previous?.Id == next.Id) return;
        DateTimeOffset[] instants = previous is null || previous.MeasuredAt == next.MeasuredAt
            ? [next.MeasuredAt] : [previous.MeasuredAt, next.MeasuredAt];
        events.Stage(new(installation.PointId, reading.RegisterId, reading.Id, instants, []), at);
    }

    public void StageVolume(PeriodObservation volume, PeriodObservationRevision? previous, DateTimeOffset at)
    {
        var next = volume.Active;
        if (next is null || previous?.Id == next.Id) return;
        Period[] periods = previous is null || previous.Period == next.Period ? [next.Period] : [previous.Period, next.Period];
        events.Stage(new(volume.OwnerId, null, null, [], periods), at);
    }

    public void StageAllocation(Guid pointId, EffectivePeriod period, DateTimeOffset at) =>
        events.Stage(new(pointId, null, null, [], [], period), at);

    public async Task StageAreaAsync(Guid branchId, Guid? spaceId, EffectivePeriod period, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        var dependencies = await allocations.AffectedByAreaAsync(branchId, spaceId, period, cancellationToken);
        foreach (var dependency in dependencies)
            StageAllocation(dependency.PointId, new(dependency.From, dependency.To), at);
    }

    public void StageTariffAssignment(TariffAssignment assignment, DateTimeOffset at) =>
        events.Stage(new(assignment.PointId, null, null, [], [],
            TariffAssignment: new(assignment.Zone, assignment.Period)), at);

    public void StageSource(Guid pointId, EffectivePeriod period, DateTimeOffset at) =>
        events.Stage(new(pointId, null, null, [], [], SourcePeriod: period), at);

    public void StageRegisterBoundary(Guid pointId, Guid registerId, DateTimeOffset boundary, DateTimeOffset at) =>
        events.Stage(new(pointId, registerId, null, [], [], RegisterEventAt: boundary), at);

    public void StageCoefficient(Installation installation, DateTimeOffset effectiveAt, DateTimeOffset at) =>
        events.Stage(new(installation.PointId, null, null, [], [], Coefficient: new(installation.Id, new(effectiveAt, installation.Period.To))), at);
}

public sealed class InvalidationScheduler(CalculationInvalidationOptions options, ICalculationRunStore runs, IReadingStore readings,
    ScopedRoleAccess access, IAggregateRepository<MeteringPoint> points,
    IAggregateRepository<BackgroundJob> jobs, IUnitOfWork unitOfWork, IClock clock)
{
    public async Task ScheduleAsync(CalculationInputChange change, CancellationToken cancellationToken)
    {
        var subject = options.ServiceSubjectId ?? throw new InvalidOperationException("The calculation service subject is unavailable.");
        await runs.LockWritesAsync(cancellationToken);
        var permissions = await access.AuthorizeServiceSubjectAsync(subject, "calculation.write", CalculationRuns.CanCalculate, cancellationToken);
        var point = await points.FindAsync(change.PointId, cancellationToken)
            ?? throw CalculationRuns.NotFound();
        var now = CalculationRuns.Timestamp(clock.UtcNow);
        var branches = await CalculationRuns.RequireBranchesAsync(runs, point.BranchIds.ToArray(), permissions, now, cancellationToken);
        var windows = await DetermineWindowsAsync(change, point, cancellationToken);
        if (windows.Length == 0) return;

        var queued = (await runs.QueuedForPointAsync(point.Id, subject, cancellationToken)).ToList();
        foreach (var window in windows)
        {
            string[]? zones = change.TariffAssignment is { } tariff ? [tariff.Zone] : null;
            var merged = await runs.EnclosePublishedLinesAsync(point.Id, window, zones, cancellationToken);
            var overlap = new List<CalculationRun>();
            for (var index = 0; index < queued.Count; index++)
            {
                var run = queued[index];
                if (run.Period.From > merged.To || merged.From > run.Period.To) continue;
                overlap.Add(run);
                queued.RemoveAt(index);
                zones = zones is null || run.TargetZones is null ? null
                    : zones.Union(run.TargetZones, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
                merged = await runs.EnclosePublishedLinesAsync(point.Id,
                    new(run.Period.From < merged.From ? run.Period.From : merged.From,
                        run.Period.To > merged.To ? run.Period.To : merged.To), zones, cancellationToken);
                index = -1;
            }
            if (overlap.Count == 0)
            {
                var job = new BackgroundJob(Guid.NewGuid(), subject, true);
                var request = new CalculationRun(job.Id, branches, merged, null, now, TargetPointId: point.Id, TargetZones: zones);
                runs.Stage(request);
                jobs.Add(job, new(subject, now, 1, "Calculation inputs changed"));
                queued.Add(request);
                continue;
            }

            var first = overlap.OrderBy(x => x.CreatedAt).ThenBy(x => x.JobId).First();
            if (first.Period != merged || !Enumerable.SequenceEqual(first.TargetZones ?? [], zones ?? [], StringComparer.Ordinal))
                await runs.UpdateTargetAsync(first.JobId, merged, zones, cancellationToken);
            queued.Add(first with { Period = merged, TargetZones = zones });
            foreach (var duplicate in overlap.Where(x => x.JobId != first.JobId))
            {
                var job = (await jobs.FindAsync(duplicate.JobId, cancellationToken))!;
                job.Cancel(new(subject, now, job.Version, "Merged into another pending calculation"));
                await runs.StageCompletionAsync(job.Id, now, cancellationToken);
            }
        }
        await unitOfWork.CommitAsync(cancellationToken);
    }

    private async Task<Period[]> DetermineWindowsAsync(CalculationInputChange change, MeteringPoint point,
        CancellationToken cancellationToken)
    {
        if ((change.TariffAssignment?.Period ?? change.AllocationPeriod ?? change.SourcePeriod) is { } effective)
        {
            var end = effective.To ?? await runs.ObservedThroughAsync(point.Id, change.TariffAssignment?.Zone, cancellationToken);
            return end is null || effective.From >= end ? [] : [new(effective.From, end.Value)];
        }

        var source = change.RegisterId is null && change.Coefficient is null ? PrimarySource.PeriodVolumes : PrimarySource.CumulativeReadings;
        Period[] touched;
        if (change.Coefficient is { } coefficient)
        {
            var end = coefficient.Period.To ?? await readings.LatestAcceptedAtAsync(coefficient.InstallationId, cancellationToken);
            touched = end is null || coefficient.Period.From >= end ? [] : [new(coefficient.Period.From, end.Value)];
        }
        else if (change.RegisterId is { } register && change.RegisterEventAt is { } boundary)
        {
            var adjacent = await readings.NeighborsAsync(register, null, boundary, cancellationToken, includeBoundaryInNext: true);
            touched = adjacent.Count == 2 ? [new(adjacent.Min(x => x.At), adjacent.Max(x => x.At))] : [];
        }
        else
        {
            touched = change.RegisterId is { } registerId
                ? await ReadingWindowsAsync(registerId, change.ReadingId, change.Instants, cancellationToken)
                : change.Periods;
        }
        return point.Source.Entries.Where(x => x.Value == source).SelectMany(entry => touched.Select(window =>
        {
            var start = entry.Period.From > window.From ? entry.Period.From : window.From;
            var end = entry.Period.To is { } limit && limit < window.To ? limit : window.To;
            return start < end ? new Period(start, end) : null;
        })).OfType<Period>().OrderBy(x => x.From).ToArray();
    }

    private async Task<Period[]> ReadingWindowsAsync(Guid register, Guid? readingId, DateTimeOffset[] instants,
        CancellationToken cancellationToken)
    {
        var windows = new List<Period>();
        foreach (var at in instants)
        {
            var neighbors = await readings.NeighborsAsync(register, readingId, at, cancellationToken);
            var times = neighbors.Select(x => x.At).Append(at).Order().ToArray();
            if (times[0] < times[^1])
                windows.Add(new(times[0], times[^1]));
        }
        return windows.ToArray();
    }
}
