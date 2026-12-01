using Energo.Domain.Common;
namespace Energo.Application.Abstractions;

/// <summary>Command-side repository. Scope authorization belongs to the use case, before mutation.</summary>
public interface IAggregateRepository<T> where T : AggregateRoot
{
    Task<T?> FindAsync(Guid id, CancellationToken cancellationToken = default);
    void Add(T aggregate, ChangeContext creation);
}
