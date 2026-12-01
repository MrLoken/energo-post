using System.Text.Json.Serialization;

namespace Energo.Contracts;

public sealed record MeterRequest(string? SerialNumber, string? Manufacturer, string? Model, Guid ResourceId,
    [property: JsonRequired] DateOnly? VerificationDueOn, Guid[]? FileIds);
public sealed record MeterResponse(Guid Id, string Version, string SerialNumber, string Manufacturer, string Model, Guid ResourceId,
    DateOnly? VerificationDueOn, Guid[] FileIds, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public sealed record MeterVerificationRequest(DateOnly? VerifiedOn, DateOnly? ValidUntil, string? Result, Guid CertificateFileId, string? Reason);
public sealed record MeterVerificationResponse(Guid Id, string Version, DateOnly VerifiedOn, DateOnly ValidUntil, string Result,
    Guid CertificateFileId, string Reason, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);
