namespace Energo.Contracts;

public sealed record UnitRequest(string? Code, string? Name, string? Dimension, string? ToBaseFactor);
public sealed record UnitResponse(Guid Id, string Version, string Code, string Name, string Dimension, string ToBaseFactor,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);
