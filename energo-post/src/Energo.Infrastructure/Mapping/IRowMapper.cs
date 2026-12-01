using Energo.Domain.Common;
using Energo.Persistence.Models;
namespace Energo.Infrastructure.Mapping;

internal interface IRowMapper<TAggregate, TRow> where TAggregate : AggregateRoot where TRow : StorageRow
{
    TRow ToRow(TAggregate aggregate);
    TAggregate FromRow(TRow row);
}
