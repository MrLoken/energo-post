namespace Energo.Contracts;

public sealed record AttendancePeriodRequest(string? From, string? To);
public sealed record AttendanceRequest(Guid BranchId, AttendancePeriodRequest? Period, int? Visitors,
    string? Source, bool? Estimated, ExternalIdRequest[]? ExternalIds);
public sealed record AttendanceCorrectionRequest(AttendanceRequest? Replacement, string? Reason);
public sealed record AttendanceRevisionResponse(int Revision, Guid? SupersedesId, string? Reason, DateTimeOffset CreatedAt, Guid CreatedBy);
public sealed record AttendanceResponse(Guid Id, string Version, Guid BranchId, AttendancePeriodResponse Period,
    int Visitors, string Source, bool Estimated, ExternalIdRequest[] ExternalIds, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt, bool Archived, AttendanceRevisionResponse RevisionInfo);
public sealed record AttendancePeriodResponse(DateTimeOffset From, DateTimeOffset To);
