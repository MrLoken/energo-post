using System.Text.Json.Serialization;

namespace Energo.Contracts;

public sealed record AllocationRecipientWire(Guid BranchId, [property: JsonRequired] Guid? SpaceId,
    [property: JsonRequired] string? Share);
public sealed record AllocationRequest(Guid MeteringPointId, BranchHistoryPeriodRequest? Period, string? Method,
    AllocationRecipientWire[]? Recipients, string? Reason);
public sealed record AllocationCorrectionRequest(AllocationRequest? Replacement, string? Reason);
public sealed record AllocationResponse(Guid Id, string Version, Guid MeteringPointId, BranchHistoryPeriodResponse Period,
    string Method, AllocationRecipientWire[] Recipients, string Reason, string State,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);
