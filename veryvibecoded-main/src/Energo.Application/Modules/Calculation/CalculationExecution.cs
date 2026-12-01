using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Exchange;

namespace Energo.Application.Modules.Calculation;

public sealed record CalculationWork(CalculationRun Run, Guid SubjectId, BranchSecurity Permissions);
public sealed record PreparedCalculation(CalculationInputs Inputs, ConsumptionProjectionResult Result, CalculationAnalysis Analysis);

public sealed class CalculationExecution(ICalculationRunStore store, ICalculationInputStore source, ScopedRoleAccess access,
    IClock clock, IAggregateRepository<BackgroundJob> jobs, IUnitOfWork unitOfWork)
{
    public Task<CalculationWork?> BeginAsync(Guid id, CancellationToken cancellationToken) => store.ExecuteLockedAsync<CalculationWork?>(async () =>
    {
        var (job, run) = await LoadAsync(id, cancellationToken);
        if (job.State is not (JobState.Queued or JobState.Running)) return null;
        var at = CalculationRuns.Timestamp(clock.UtcNow);
        var grants = await AuthorizeAsync(job, run, at, cancellationToken);
        if (grants is null)
        {
            await FailAsync(job, at, "permissionDenied", cancellationToken);
            return null;
        }
        if (job.State == JobState.Queued)
        {
            job.Start(new(job.SubjectId, at, job.Version, "Calculation started"));
            await unitOfWork.CommitAsync(cancellationToken);
        }
        return new(run, job.SubjectId, grants);
    }, cancellationToken);

    public async Task<PreparedCalculation> CalculateAsync(CalculationWork work, CancellationToken cancellationToken)
    {
        var at = CalculationRuns.Timestamp(clock.UtcNow);
        var inputs = await source.ReadAsync(work.Run.BranchIds, work.Permissions, work.Run.Period, at, cancellationToken,
            work.Run.TargetPointId, work.Run.TargetZones);
        var result = ConsumptionProjection.Calculate(inputs, work.Run.BranchIds, work.Run.Period, cancellationToken, work.Run.TargetZones);
        return new(inputs, result, CalculationAnalysis.Build(work.Run, inputs, result, CalculationRuns.Timestamp(clock.UtcNow)));
    }

    public async Task PublishAsync(Guid id, PreparedCalculation calculation, CancellationToken cancellationToken)
    {
        await store.LockWritesAsync(cancellationToken);
        var (job, run) = await LoadAsync(id, cancellationToken);
        if (job.State != JobState.Running) return;
        var at = CalculationRuns.Timestamp(clock.UtcNow);
        var grants = await AuthorizeAsync(job, run, at, cancellationToken);
        if (grants is null)
        {
            await FailAsync(job, at, "permissionDenied", cancellationToken);
            return;
        }
        var current = await source.ReadAsync(run.BranchIds, grants, run.Period, at, cancellationToken, run.TargetPointId, run.TargetZones);
        if (current.InputVersion != calculation.Inputs.InputVersion)
            throw new DomainException("calculationInputsChanged", "The calculation inputs changed and must be reloaded.");

        await store.StagePublicationAsync(id, at, calculation.Inputs, calculation.Result, calculation.Analysis, cancellationToken);
        job.Succeed(id, new(job.SubjectId, at, job.Version, "Calculation published"));
        await unitOfWork.CommitAsync(cancellationToken);
    }

    public async Task RecordFailureAsync(Guid id, string code, CancellationToken cancellationToken)
    {
        await store.LockWritesAsync(cancellationToken);
        var (job, _) = await LoadAsync(id, cancellationToken);
        if (job.State is JobState.Queued or JobState.Running)
            await FailAsync(job, CalculationRuns.Timestamp(clock.UtcNow), code, cancellationToken);
    }

    private async Task<(BackgroundJob Job, CalculationRun Run)> LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        var job = await jobs.FindAsync(id, cancellationToken);
        var run = await store.FindAsync(id, cancellationToken);
        return job is not null && run is not null ? (job, run)
            : throw new DomainException("missingCalculationJob", "The queued calculation is missing.");
    }

    private async Task<BranchSecurity?> AuthorizeAsync(BackgroundJob job, CalculationRun run, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        try
        {
            var grants = run.TargetPointId is not null
                ? await access.AuthorizeServiceSubjectAsync(job.SubjectId, "calculation.write", CalculationRuns.CanCalculate, cancellationToken)
                : await access.AuthorizeSubjectAsync(job.SubjectId, run.IntegrationTokenId, "calculation.write",
                    CalculationRuns.CanCalculate, cancellationToken);
            await CalculationRuns.RequireBranchesAsync(store, run.BranchIds, grants, at, cancellationToken);
            return grants;
        }
        catch (AccessCommandException exception) when (exception.Code is "permissionDenied" or "unauthenticated" or "resourceNotFound")
        {
            return null;
        }
    }

    private async Task FailAsync(BackgroundJob job, DateTimeOffset at, string code, CancellationToken cancellationToken)
    {
        if (job.State == JobState.Queued)
            job.Start(new(job.SubjectId, at, job.Version, "Processing queued calculation"));
        job.Fail(code, new(job.SubjectId, at, job.Version, "Calculation failed"));
        await store.StageCompletionAsync(job.Id, at, cancellationToken);
        await unitOfWork.CommitAsync(cancellationToken);
    }
}
