namespace Energo.Contracts;

public sealed record TariffRequest(string? Name, Guid ResourceId, Guid UnitId, string? Zone, string? Rate,
    string? Currency, string? VatMode, string? VatRate);
public sealed record TariffResponse(Guid Id, string Version, string Name, Guid ResourceId, Guid UnitId, string Zone, string Rate,
    string Currency, string VatMode, string VatRate, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public sealed record TariffAssignmentRequest(Guid MeteringPointId, Guid TariffId, BranchHistoryPeriodRequest? Period, string? Reason);
public sealed record TariffAssignmentCorrectionRequest(TariffAssignmentRequest? Replacement, string? Reason);
public sealed record TariffAssignmentResponse(Guid Id, string Version, Guid MeteringPointId, Guid TariffId, BranchHistoryPeriodResponse Period,
    string Reason, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);
