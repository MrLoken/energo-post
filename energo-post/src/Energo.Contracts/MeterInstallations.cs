using System.Text.Json.Serialization;

namespace Energo.Contracts;

public sealed record InstalledRegisterRequest(Guid Id, string? Name, string? TariffZone, Guid UnitId,
    [property: JsonRequired] string? Modulus);
public sealed record InstalledRegisterResponse(Guid Id, string Name, string TariffZone, Guid UnitId, string? Modulus);
public sealed record RegisterValueRequest(Guid RegisterId, string? Value);
public sealed record RegisterValueResponse(Guid RegisterId, string Value);
public sealed record InstallationRequest(Guid MeteringPointId, Guid MeterId, string? InstalledAt, string? Coefficient,
    InstalledRegisterRequest[]? Registers, RegisterValueRequest[]? InitialValues);
public sealed record InstallationResponse(Guid Id, string Version, Guid MeteringPointId, Guid MeterId, DateTimeOffset InstalledAt,
    DateTimeOffset? RemovedAt, string Coefficient, InstalledRegisterResponse[] Registers, RegisterValueResponse[] InitialValues,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);
public sealed record RemoveInstallationRequest(string? RemovedAt, RegisterValueRequest[]? FinalValues, string? Reason);
public sealed record ReplaceInstallationRequest(string? RemovedAt, RegisterValueRequest[]? FinalValues,
    InstallationRequest? NewInstallation, string? Reason);
public sealed record InstallationRegisterEventRequest(Guid RegisterId, string? OccurredAt, string? Before, string? After,
    string? Kind, int? RolloverCount, string? Reason);
public sealed record InstallationCoefficientRequest(string? EffectiveAt, string? Coefficient, string? Reason);
