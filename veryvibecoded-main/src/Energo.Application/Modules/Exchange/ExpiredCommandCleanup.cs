namespace Energo.Application.Modules.Exchange;

public interface IExpiredCommandStore
{
    Task<int> DeleteBatchAsync(int limit, CancellationToken cancellationToken);
}

/// <summary>One bounded maintenance pass; audit and business data are never removed.</summary>
public sealed class ExpiredCommandCleanup(IExpiredCommandStore store)
{
    public Task<int> RunAsync(CancellationToken cancellationToken) => store.DeleteBatchAsync(500, cancellationToken);
}
