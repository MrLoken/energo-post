namespace Energo.Contracts;

public sealed record ResourceRequest(string? Code, string? Name, string? Dimension, Guid BaseUnitId);
public sealed record ResourceResponse(Guid Id, string Version, string Code, string Name, string Dimension, Guid BaseUnitId,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);
