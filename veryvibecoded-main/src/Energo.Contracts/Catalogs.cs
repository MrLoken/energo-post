namespace Energo.Contracts;

public sealed record CatalogRequest(string? Code, string? Name, string? Kind);
public sealed record CatalogResponse(Guid Id, string Version, string Code, string Name, string Kind,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public sealed record CatalogEntryRequest(string? Code, string? Name,
    Dictionary<Guid, System.Text.Json.JsonElement>? Fields);
public sealed record CatalogEntryResponse(Guid Id, string Version, string Code, string Name,
    IReadOnlyDictionary<Guid, object> Fields, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);
