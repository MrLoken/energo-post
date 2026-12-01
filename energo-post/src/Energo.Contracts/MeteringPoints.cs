using System.Text.Json;
using System.Text.Json.Serialization;

namespace Energo.Contracts;

public sealed record MeteringPointRequest(string? Name, Guid ResourceId, Guid UnitId, Guid[]? BranchIds,
    [property: JsonRequired] Guid? ParentId, string? AggregationRole, string? PrimarySource, Dictionary<Guid, JsonElement>? Fields);

public sealed record MeteringPointResponse(Guid Id, string Version, string Name, Guid ResourceId, Guid UnitId, Guid[] BranchIds,
    Guid? ParentId, string AggregationRole, string PrimarySource, IReadOnlyDictionary<Guid, object> Fields,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public sealed record SourceRuleRequest(BranchHistoryPeriodRequest? Period, string? Source, string? Reason);

public sealed record SourceRuleResponse(Guid Id, string Version, BranchHistoryPeriodResponse Period, string Source, string Reason,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);
