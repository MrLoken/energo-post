using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Calculation;
using Energo.Application.Modules.Exchange;
using Energo.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Energo.Infrastructure.Calculation;

internal sealed class CalculationWorker(IServiceScopeFactory scopes, CalculationInvalidationOptions invalidation,
    ILogger<CalculationWorker> logger) : BackgroundService
{
    private const string Consumer = "calculation";
    private readonly string[] supportedEvents = invalidation.ServiceSubjectId is null
        ? [CalculationRuns.StartedEvent] : [CalculationRuns.StartedEvent, CalculationInvalidations.EventType];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                OutboxLease? lease;
                await using (var claim = scopes.CreateAsyncScope())
                {
                    var outbox = claim.ServiceProvider.GetRequiredService<IOutboxStore>();
                    lease = (await outbox.ClaimAsync(Consumer, supportedEvents, 1, stoppingToken)).SingleOrDefault();
                }
                await RecoverExpiredAsync(stoppingToken);
                if (lease is not null)
                {
                    await ProcessAsync(lease, stoppingToken);
                    continue;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception error)
            {
                logger.LogWarning("Calculation queue could not be read ({ErrorType}).", error.GetType().Name);
            }
            await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
        }
    }

    private async Task ProcessAsync(OutboxLease lease, CancellationToken stoppingToken)
    {
        using var payload = JsonDocument.Parse(lease.Payload);
        Guid? job = lease.Type == CalculationRuns.StartedEvent ? payload.RootElement.GetProperty("AggregateId").GetGuid() : null;
        using var execution = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var heartbeat = RenewAsync(lease, execution);
        try
        {
            if (job is not { } jobId)
            {
                var change = payload.RootElement.Deserialize<CalculationInputChange>()
                    ?? throw new InvalidOperationException("Invalid calculation input event.");
                await using var schedule = scopes.CreateAsyncScope();
                var storage = schedule.ServiceProvider.GetRequiredService<IOutboxStore>();
                var scheduler = schedule.ServiceProvider.GetRequiredService<InvalidationScheduler>();
                await storage.CompleteAsync(lease, token => scheduler.ScheduleAsync(change, token), execution.Token);
                return;
            }

            CalculationWork? work;
            await using (var start = scopes.CreateAsyncScope())
                work = await start.ServiceProvider.GetRequiredService<CalculationExecution>().BeginAsync(jobId, execution.Token);

            PreparedCalculation? prepared = null;
            if (work is not null)
            {
                await using var compute = scopes.CreateAsyncScope();
                prepared = await compute.ServiceProvider.GetRequiredService<CalculationExecution>().CalculateAsync(work, execution.Token);
            }

            await using var publish = scopes.CreateAsyncScope();
            var services = publish.ServiceProvider;
            var outbox = services.GetRequiredService<IOutboxStore>();
            var coordinator = services.GetRequiredService<CalculationExecution>();
            await outbox.CompleteAsync(lease, token => prepared is null ? Task.CompletedTask : coordinator.PublishAsync(jobId, prepared, token),
                execution.Token);
        }
        catch (OperationCanceledException) when (execution.IsCancellationRequested)
        {
            stoppingToken.ThrowIfCancellationRequested();
        }
        catch (Exception error)
        {
            var code = error switch
            {
                DomainException { Code: "calculationInputsChanged" } => "calculationInputsChanged",
                Energo.Application.Modules.Access.AccessCommandException
                    { Code: "permissionDenied" or "resourceNotFound" or "unauthenticated" } => "permissionDenied",
                _ => "calculationFailed"
            };
            logger.LogWarning("Calculation event {EventId} attempt {Attempt} ended with {ErrorCode} ({ErrorType}).",
                lease.EventId, lease.Attempt, code, error.GetType().Name);
            await using var failed = scopes.CreateAsyncScope();
            var services = failed.ServiceProvider;
            var outbox = services.GetRequiredService<IOutboxStore>();
            if (lease.Attempt == 6 && job is { } failedJob)
                await outbox.CompleteAsync(lease,
                    token => services.GetRequiredService<CalculationExecution>().RecordFailureAsync(failedJob, code, token), execution.Token);
            else
                await outbox.FailAsync(lease, code, execution.Token);
        }
        finally
        {
            await execution.CancelAsync();
            await heartbeat;
        }
    }

    private async Task RenewAsync(OutboxLease lease, CancellationTokenSource execution)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        try
        {
            while (await timer.WaitForNextTickAsync(execution.Token))
            {
                await using var renewal = scopes.CreateAsyncScope();
                var store = renewal.ServiceProvider.GetRequiredService<IOutboxStore>();
                if (await store.RenewAsync(lease, execution.Token)) continue;
                await execution.CancelAsync();
                return;
            }
        }
        catch (OperationCanceledException) when (execution.IsCancellationRequested) { }
        catch (Exception error)
        {
            logger.LogWarning("Calculation lease renewal failed ({ErrorType}).", error.GetType().Name);
            await execution.CancelAsync();
        }
    }

    private async Task RecoverExpiredAsync(CancellationToken cancellationToken)
    {
        Guid[] ids;
        await using (var scan = scopes.CreateAsyncScope())
            ids = await scan.ServiceProvider.GetRequiredService<ICalculationRunStore>().ExpiredRunsAsync(cancellationToken);
        foreach (var id in ids)
        {
            await using var recovery = scopes.CreateAsyncScope();
            var store = recovery.ServiceProvider.GetRequiredService<ICalculationRunStore>();
            var coordinator = recovery.ServiceProvider.GetRequiredService<CalculationExecution>();
            await store.ExecuteLockedAsync(async () =>
            {
                await coordinator.RecordFailureAsync(id, "leaseExpired", cancellationToken);
                return true;
            }, cancellationToken);
        }
    }
}

internal sealed class WorkerActor : ICurrentActor
{
    public Guid? UserId => null;
    public bool IsAuthenticated => false;
}
