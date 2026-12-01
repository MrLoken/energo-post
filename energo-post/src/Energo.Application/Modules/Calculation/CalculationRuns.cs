using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Exchange;

namespace Energo.Application.Modules.Calculation;

public sealed record CalculationRequestInput(Guid[] BranchIds, Period Period, string Reason);
public sealed record CalculationRun(Guid JobId, Guid[] BranchIds, Period Period, Guid? IntegrationTokenId,
    DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt = null, string? InputVersion = null, Guid? TargetPointId = null, string[]? TargetZones = null);
public sealed record CalculationJobView(Guid Id, long Version, JobState State, int Progress, bool Cancellable,
    Guid? ResultId, string? ErrorCode, DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt);

public interface ICalculationRunStore
{
    Task<T> ExecuteCommandAsync<T>(Guid actorId, string operation, Guid? target, AccessCommandKey key, DateTimeOffset at,
        int status, Func<Task> authorize, Func<Task<T>> execute, CancellationToken cancellationToken);
    Task<T> ExecuteLockedAsync<T>(Func<Task<T>> execute, CancellationToken cancellationToken);
    Task LockWritesAsync(CancellationToken cancellationToken);
    Task<Guid[]> VisibleBranchesAsync(Guid[] branchIds, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken);
    Task<CalculationRun?> FindAsync(Guid jobId, CancellationToken cancellationToken);
    Task<CalculationAnalysis> ReadResultAsync(CalculationRun run, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<CalculationJobView>> ListAsync(Guid actorId, BranchSecurity grants, DirectoryFilters filters,
        long water, DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken);
    Task<Guid[]> ExpiredRunsAsync(CancellationToken cancellationToken);
    Task<DateTimeOffset?> ObservedThroughAsync(Guid pointId, string? zone, CancellationToken cancellationToken);
    Task<Period> EnclosePublishedLinesAsync(Guid pointId, Period period, string[]? zones, CancellationToken cancellationToken);
    Task<IReadOnlyList<CalculationRun>> QueuedForPointAsync(Guid pointId, Guid subject, CancellationToken cancellationToken);
    Task UpdateTargetAsync(Guid jobId, Period period, string[]? zones, CancellationToken cancellationToken);
    void Stage(CalculationRun run);
    Task StageCompletionAsync(Guid jobId, DateTimeOffset completedAt, CancellationToken cancellationToken);
    Task StagePublicationAsync(Guid jobId, DateTimeOffset completedAt, CalculationInputs inputs,
        ConsumptionProjectionResult result, CalculationAnalysis analysis, CancellationToken cancellationToken);
}

public sealed class CalculationRuns(ICalculationRunStore store, IBranchStore snapshots, ScopedRoleAccess access,
    ICurrentActor actor, IClock clock, IAggregateRepository<BackgroundJob> jobs, IUnitOfWork unitOfWork, DirectoryCursor cursor)
{
    public const string StartedEvent = "startCalculation.v1";
    internal static bool CanCalculate(Role role) => role is Role.Operations or Role.RegionalManager or Role.Administrator;

    public async Task<CalculationJobView> StartAsync(CalculationRequestInput input, AccessCommandKey key, CancellationToken cancellationToken)
    {
        var actorId = ActorId();
        var at = Timestamp(clock.UtcNow);
        var branchIds = Rules.Ids(input.BranchIds).ToArray();
        var reason = Rules.Text(input.Reason);
        Guid[] target = [];
        var view = await store.ExecuteCommandAsync(actorId, "startCalculation", null, key, at, 202, async () =>
        {
            var grants = await access.AuthorizeAsync("calculation.write", CanCalculate, cancellationToken);
            target = await RequireBranchesAsync(store, branchIds, grants, at, cancellationToken);
        }, async () =>
        {
            var job = new BackgroundJob(Guid.NewGuid(), actorId, true);
            var run = new CalculationRun(job.Id, target, input.Period, actor.IntegrationTokenId, at);
            store.Stage(run);
            jobs.Add(job, new(actorId, at, 1, reason));
            await unitOfWork.CommitAsync(cancellationToken);
            return View(job, run);
        }, cancellationToken);
        // With an empty branch list the current grant may resolve to different branches on a replay.
        await snapshots.ReadSnapshotAsync(async () =>
        {
            var grants = await access.AuthorizeAsync("calculation.write", CanCalculate, cancellationToken);
            var run = await store.FindAsync(view.Id, cancellationToken) ?? throw NotFound();
            return await RequireBranchesAsync(store, run.BranchIds, grants, at, cancellationToken);
        }, cancellationToken);
        return view;
    }

    public Task<CalculationJobView> GetAsync(Guid id, CancellationToken cancellationToken) =>
        snapshots.ReadSnapshotAsync(async () =>
        {
            var (job, run) = await FindVisibleAsync(id, "exchange.read", Timestamp(clock.UtcNow), cancellationToken);
            return View(job, run);
        }, cancellationToken);

    public Task<CalculationAnalysis> GetResultAsync(Guid id, CancellationToken cancellationToken) =>
        snapshots.ReadSnapshotAsync(async () =>
        {
            var (job, run) = await FindVisibleAsync(id, "exchange.read", Timestamp(clock.UtcNow), cancellationToken);
            if (job.State is JobState.Queued or JobState.Running)
                throw new AccessCommandException("jobNotReady", "The calculation is still running.");
            if (job.State != JobState.Succeeded || run.InputVersion is null)
                throw new AccessCommandException("resourceNotFound", "This job has no published result.");
            return await store.ReadResultAsync(run, cancellationToken);
        }, cancellationToken);

    public Task<DirectoryPage<CalculationJobView>> ListAsync(DirectoryFilters filters, string? token,
        CancellationToken cancellationToken) => snapshots.ReadSnapshotAsync(async () =>
    {
        var at = Timestamp(clock.UtcNow);
        var actorId = ActorId();
        var grants = await access.AuthorizeAsync("exchange.read", _ => true, cancellationToken);
        var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            directory = "calculationJobs", actorId, filters, grants.Version
        })));
        var current = token is null ? null : cursor.Read(token, binding, at);
        var water = current?.HighWater ?? await store.HighWaterAsync(cancellationToken);
        var jobsPage = await store.ListAsync(actorId, grants, filters, water, current?.After, at, cancellationToken);
        var next = jobsPage.Count > filters.Limit
            ? cursor.Write(water, new(jobsPage[filters.Limit - 1].CreatedAt, jobsPage[filters.Limit - 1].Id),
                current?.ExpiresAt ?? at.AddDays(1), binding) : null;
        return new DirectoryPage<CalculationJobView>(jobsPage.Take(filters.Limit).ToArray(), next);
    }, cancellationToken);

    public Task<CalculationJobView> CancelAsync(Guid id, long version, string reason, AccessCommandKey key,
        CancellationToken cancellationToken)
    {
        var at = Timestamp(clock.UtcNow);
        var actorId = ActorId();
        (BackgroundJob Job, CalculationRun Run)? visible = null;
        return store.ExecuteCommandAsync(actorId, "cancelJob", id, key, at, 200,
            async () => visible = await FindVisibleAsync(id, "exchange.write", at, cancellationToken), async () =>
            {
                var (job, run) = visible!.Value;
                if (job.Version != version)
                    throw new AccessCommandException("versionConflict", "The job version changed.", job.Version);
                if (run.TargetPointId is not null || !job.CanCancel || job.State is not (JobState.Queued or JobState.Running))
                    throw new AccessCommandException("jobNotCancellable", "This job cannot be cancelled.");
                job.Cancel(new(actorId, at, version, reason));
                await store.StageCompletionAsync(id, at, cancellationToken);
                await unitOfWork.CommitAsync(cancellationToken);
                return View(job, run with { CompletedAt = at });
            }, cancellationToken);
    }

    private async Task<(BackgroundJob Job, CalculationRun Run)> FindVisibleAsync(Guid id, string permission,
        DateTimeOffset at, CancellationToken cancellationToken)
    {
        var grants = await access.AuthorizeAsync(permission, _ => true, cancellationToken);
        var job = await jobs.FindAsync(id, cancellationToken);
        var run = await store.FindAsync(id, cancellationToken);
        if (job is null || run is null || job.SubjectId != ActorId())
            throw NotFound();
        await RequireBranchesAsync(store, run.BranchIds, grants, at, cancellationToken);
        return (job, run);
    }

    internal static async Task<Guid[]> RequireBranchesAsync(ICalculationRunStore store, Guid[] branchIds,
        BranchSecurity grants, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var visible = await store.VisibleBranchesAsync(branchIds, grants, at, cancellationToken);
        if (branchIds.Length > 0 && visible.Length != branchIds.Length)
            throw NotFound();
        if (visible.Length == 0)
            throw new AccessCommandException("permissionDenied", "No branches are available for calculation.");
        return visible;
    }

    private Guid ActorId() => actor.IsAuthenticated && actor.UserId is { } id && id != Guid.Empty
        ? id : throw new AccessCommandException("unauthenticated", "Authentication required.");

    internal static DateTimeOffset Timestamp(DateTimeOffset value) => value.ToUniversalTime().AddTicks(-(value.Ticks % 10));
    internal static AccessCommandException NotFound() => new("resourceNotFound", "Calculation job or branch not found.");
    private static CalculationJobView View(BackgroundJob job, CalculationRun run) =>
        new(job.Id, job.Version, job.State, job.Progress, run.TargetPointId is null && job.CanCancel
            && job.State is (JobState.Queued or JobState.Running),
            job.ResultId, job.ErrorCode, run.CreatedAt, run.CompletedAt);
}
