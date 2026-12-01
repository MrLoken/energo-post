using Energo.Application.Abstractions;
using Energo.Domain.Common;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
namespace Energo.Infrastructure.Repositories;

internal sealed class AggregateRepository<TAggregate, TRow>(EnergoDbContext db, PersistenceSession session, IRowMapper<TAggregate, TRow> mapper)
    : IAggregateRepository<TAggregate> where TAggregate : AggregateRoot where TRow : StorageRow
{
    public async Task<TAggregate?> FindAsync(Guid id, CancellationToken cancellationToken = default)
    {
        Rules.Id(id); session.EnsureUsable();
        if (session.Find<TAggregate>(id) is { } cached) return cached;
        var row = await db.Set<TRow>().SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (row is null) return null;
        var aggregate = mapper.FromRow(row);
        session.Track(aggregate, row, mapper, null);
        return aggregate;
    }
    public void Add(TAggregate aggregate, ChangeContext creation)
    {
        session.EnsureUsable();
        Rules.Require(creation.ExpectedVersion == 1, "invalidVersion", "Creation must originate from a new aggregate.");
        if (session.Find<TAggregate>(aggregate.Id) is not null) throw new InvalidOperationException("Aggregate is already tracked.");
        var row = mapper.ToRow(aggregate); db.Set<TRow>().Add(row); session.Track(aggregate, row, mapper, creation);
    }
}
