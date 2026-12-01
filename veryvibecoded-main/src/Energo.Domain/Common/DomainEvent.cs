namespace Energo.Domain.Common;
public abstract record DomainEvent(Guid EventId, DateTimeOffset OccurredAt);
