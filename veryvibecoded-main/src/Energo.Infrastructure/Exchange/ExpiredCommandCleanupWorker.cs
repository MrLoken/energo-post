using Energo.Application.Modules.Exchange;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Energo.Infrastructure.Exchange;

internal sealed class ExpiredCommandCleanupWorker(IServiceScopeFactory scopes, ILogger<ExpiredCommandCleanupWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        try
        {
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var deleted = await scope.ServiceProvider.GetRequiredService<ExpiredCommandCleanup>().RunAsync(stoppingToken);
                    if (deleted > 0) logger.LogInformation("Removed {Count} expired command receipts.", deleted);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                catch (Exception error)
                {
                    // Database errors may contain request/connection data; log only the failure type.
                    logger.LogWarning("Expired command cleanup failed ({ErrorType}); next attempt in one minute.", error.GetType().Name);
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
