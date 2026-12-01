namespace Energo.Contracts;

public sealed record VolumePeriodRequest(string? From, string? To);
public sealed record VolumePeriodResponse(DateTimeOffset From, DateTimeOffset To);
public sealed record PeriodVolumeRequest(Guid MeteringPointId, string? TariffZone, VolumePeriodRequest? Period,
    string? Volume, Guid UnitId, string? Source, bool? Estimated, Guid[]? FileIds, ExternalIdRequest[]? ExternalIds);
public sealed record PeriodVolumeCorrectionRequest(PeriodVolumeRequest? Replacement, string? Reason);
public sealed record PeriodVolumeResponse(Guid Id, string Version, Guid MeteringPointId, string TariffZone, VolumePeriodResponse Period,
    string Volume, Guid UnitId, string Source, bool Estimated, Guid[] FileIds, ExternalIdRequest[] ExternalIds,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived, string State, ObservationRevisionResponse RevisionInfo);
