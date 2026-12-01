using System.Text.Json;
using System.Text.Json.Serialization;
namespace Energo.Contracts;

public sealed record CalendarItemResponse(Guid WorkOrderId, Guid BranchId, string Title, DateTimeOffset ScheduledAt, DateTimeOffset DueAt, string Status, bool Overdue);

public sealed record WorkChecklistItem([property: JsonRequired] Guid Id, string? Label, [property: JsonRequired] bool Required);
public sealed record WorkOrderRequest(Guid BranchId, [property: JsonRequired] Guid? EquipmentId, Guid WorkTypeId,
    string? Title, string? Description, string? ScheduledAt, string? DueAt, [property: JsonRequired] Guid? AssigneeId,
    [property: JsonRequired] Guid? ContractorId, WorkChecklistItem[]? Checklist, [property: JsonRequired] string? PlannedCost,
    Dictionary<Guid, JsonElement>? Fields);
public sealed record WorkAnswerRequest(Guid ItemId, [property: JsonRequired] bool Done, [property: JsonRequired] string? Comment);
public sealed record WorkSubmissionRequest(WorkAnswerRequest[]? Answers, Guid[]? FileIds, [property: JsonRequired] string? ActualCost, string? Comment);
public sealed record WorkAssignmentRequest([property: JsonRequired] Guid? AssigneeId, [property: JsonRequired] Guid? ContractorId, string? Reason);
public sealed record WorkRescheduleRequest(string? ScheduledAt, string? DueAt, string? Reason);
public sealed record WorkOrderResponse(Guid Id, string Version, Guid BranchId, Guid? EquipmentId, Guid WorkTypeId,
    string Title, string Description, DateTimeOffset ScheduledAt, DateTimeOffset DueAt, Guid? AssigneeId, Guid? ContractorId,
    WorkChecklistItem[] Checklist, string? PlannedCost, IReadOnlyDictionary<Guid, object> Fields,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived, string Status, bool Overdue,
    string? ActualCost, Guid? PlanId, string? OccurrenceKey);
