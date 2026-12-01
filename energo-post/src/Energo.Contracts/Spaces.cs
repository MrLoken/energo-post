using System.Text.Json;

namespace Energo.Contracts;

public sealed record SpaceRequest(Guid BranchId, string? Name, int? Floor, string? Area, Dictionary<Guid, JsonElement>? Fields);
public sealed record SpaceResponse(Guid Id, string Version, Guid BranchId, string Name, int Floor, string Area,
    IReadOnlyDictionary<Guid, object> Fields, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public sealed record SpaceHistoryRequest(BranchHistoryPeriodRequest? Period, string? Area, string? Reason);
public sealed record SpaceHistoryResponse(Guid Id, string Version, BranchHistoryPeriodResponse Period, string Area, string Reason,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);
