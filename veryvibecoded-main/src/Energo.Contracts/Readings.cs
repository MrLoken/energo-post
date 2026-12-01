using System.Text.Json.Serialization;

namespace Energo.Contracts;

public sealed record ReadingRequest(Guid InstallationId, Guid RegisterId, string? MeasuredAt, string? Value, string? Source,
    [property: JsonRequired] string? SourceReference, Guid[]? FileIds, ExternalIdRequest[]? ExternalIds);
public sealed record ReadingCorrectionRequest(string? MeasuredAt, string? Value, string? Reason, Guid[]? FileIds);
public sealed record ObservationDecisionRequest(string? Decision, string? Reason);
public sealed record ObservationRevisionResponse(int Revision, Guid? SupersedesId, string? Reason, DateTimeOffset CreatedAt, Guid CreatedBy);
public sealed record ReadingResponse(Guid Id, string Version, Guid InstallationId, Guid RegisterId, DateTimeOffset MeasuredAt, string Value,
    string Source, string? SourceReference, Guid[] FileIds, ExternalIdRequest[] ExternalIds,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived, string State, ObservationRevisionResponse RevisionInfo);
