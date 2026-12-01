using System.Text.Json.Serialization;

namespace Energo.Contracts;

public sealed record AnomalyRuleRequest(string? Name, string? Kind, [property: JsonRequired] Guid? ResourceId,
    RoleScopeRequest? Scope, string? Threshold, int? MinimumHistoryPeriods, bool? Enabled);

public sealed record AnomalyRuleResponse(Guid Id, string Version, string Name, string Kind, Guid? ResourceId,
    AccessScopeResponse Scope, string Threshold, int MinimumHistoryPeriods, bool Enabled,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);
