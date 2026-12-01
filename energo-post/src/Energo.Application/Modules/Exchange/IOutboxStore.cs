namespace Energo.Application.Modules.Exchange;

public sealed record OutboxLease(Guid EventId, Guid LeaseToken, string Consumer, string Type, string Payload, int Attempt, DateTimeOffset LeaseUntil);

/// <summary>Durable delivery port. Claim only event types supported by the registered pipeline.</summary>
public interface IOutboxStore
{
    Task<IReadOnlyList<OutboxLease>> ClaimAsync(string consumer, IReadOnlyCollection<string> supportedTypes, int limit, CancellationToken cancellationToken);
    Task<bool> RenewAsync(OutboxLease lease, CancellationToken cancellationToken);
    /// <summary>Runs a short persistence callback and commits its effects with inbox and acknowledgement.</summary>
    Task<bool> CompleteAsync(OutboxLease lease, Func<CancellationToken, Task> persistResult, CancellationToken cancellationToken);
    Task<bool> FailAsync(OutboxLease lease, string errorCode, CancellationToken cancellationToken);
    Task<bool> RetryFailedAsync(Guid eventId, CancellationToken cancellationToken);
}
