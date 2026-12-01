using System.Text.Json;
using Energo.Application.Modules.Calculation;
using Energo.Persistence;

namespace Energo.Infrastructure.Calculation;

internal sealed class PostgresCalculationInvalidationEvents(EnergoDbContext db) : ICalculationInvalidationEvents
{
    public void Stage(CalculationInputChange change, DateTimeOffset at) => db.OutboxMessages.Add(new()
    {
        Id = Guid.NewGuid(), OccurredAt = at, Type = CalculationInvalidations.EventType, Payload = JsonSerializer.Serialize(change)
    });
}
