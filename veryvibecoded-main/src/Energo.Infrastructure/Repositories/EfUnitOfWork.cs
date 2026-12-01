using Energo.Application.Abstractions;
using Energo.Persistence;
namespace Energo.Infrastructure.Repositories;
internal sealed class EfUnitOfWork(PersistenceSession session) : IUnitOfWork
{
    public Task CommitAsync(CancellationToken cancellationToken = default) => session.CommitAsync(cancellationToken);
}
