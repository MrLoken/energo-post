using System.Text.Json;
using System.Text.Json.Serialization;

namespace Energo.Contracts;

public sealed record BranchAddressRequest(string? PostalCode, string? Region, string? Locality, string? Street, string? Building,
    [property: JsonRequired] string? Latitude, [property: JsonRequired] string? Longitude);
public sealed record ScheduleDayRequest(int? Weekday, string? OpensAt, string? ClosesAt, bool? EndsNextDay);
public sealed record ScheduleExceptionRequest(DateOnly? Date, bool? Closed, ScheduleDayRequest[]? Intervals);
public sealed record ScheduleRequest(ScheduleDayRequest[]? Weekly, ScheduleExceptionRequest[]? Exceptions);
public sealed record ExternalIdRequest(string? Source, string? Value);
public sealed record BranchCreateRequest(string? Code, string? Name, BranchAddressRequest? Address, Guid RegionId, Guid TypeId,
    string? Area, int Floors, string? Timezone, ScheduleRequest? OpeningHours, Guid[]? ResponsibleUserIds, DateOnly? OperationFrom,
    [property: JsonRequired] DateOnly? OperationTo, Guid[]? PhotoFileIds, Guid[]? DocumentFileIds,
    Dictionary<Guid, JsonElement>? Fields, ExternalIdRequest[]? ExternalIds);
public sealed record BranchUpdateRequest(string? Name, BranchAddressRequest? Address, Guid TypeId, int Floors,
    Guid[]? ResponsibleUserIds, Guid[]? PhotoFileIds, Guid[]? DocumentFileIds, Dictionary<Guid, JsonElement>? Fields);
public sealed record BranchResponse(Guid Id, string Version, string Code, string Name, BranchAddressRequest Address,
    Guid RegionId, Guid TypeId, string Area, int Floors, string Timezone, ScheduleRequest OpeningHours,
    Guid[] ResponsibleUserIds, DateOnly OperationFrom, DateOnly? OperationTo, Guid[] PhotoFileIds, Guid[] DocumentFileIds,
    IReadOnlyDictionary<Guid, object> Fields, ExternalIdRequest[] ExternalIds, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public sealed record BranchHistoryPeriodRequest(string? From, [property: JsonRequired] string? To);
public sealed record BranchHistoryRequest(BranchHistoryPeriodRequest? Period, Guid RegionId, string? Area, string? Timezone,
    ScheduleRequest? OpeningHours, string? Reason);
public sealed record BranchHistoryPeriodResponse(DateTimeOffset From, DateTimeOffset? To);
public sealed record BranchHistoryResponse(Guid Id, string Version, BranchHistoryPeriodResponse Period, Guid RegionId,
    string Area, string Timezone, ScheduleRequest OpeningHours, string Reason, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt, bool Archived);
