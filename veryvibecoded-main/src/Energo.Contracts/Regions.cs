namespace Energo.Contracts;

public sealed record RegionRequest(string? Code, string? Name);
public sealed record RegionResponse(Guid Id, string Version, string Code, string Name,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);
