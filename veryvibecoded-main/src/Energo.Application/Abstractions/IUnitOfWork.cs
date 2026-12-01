namespace Energo.Application.Abstractions;
public interface IUnitOfWork
{
    Task CommitAsync(CancellationToken cancellationToken = default);
}
