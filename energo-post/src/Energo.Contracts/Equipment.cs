using System.Text.Json;
using System.Text.Json.Serialization;

namespace Energo.Contracts;

public sealed record EquipmentRequest(Guid BranchId, [property: JsonRequired] Guid? SpaceId, Guid TypeId, string? Name,
    [property: JsonRequired] string? SerialNumber, [property: JsonRequired] DateOnly? InstalledOn,
    Dictionary<Guid, JsonElement>? Fields, Guid[]? FileIds);
public sealed record EquipmentResponse(Guid Id, string Version, Guid BranchId, Guid? SpaceId, Guid TypeId, string Name,
    string? SerialNumber, DateOnly? InstalledOn, Guid[] FileIds, IReadOnlyDictionary<Guid, object> Fields,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);
