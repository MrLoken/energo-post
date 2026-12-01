using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Analytics;
using Energo.Domain.Modules.Automation;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Exchange;
using Energo.Domain.Modules.Maintenance;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;
namespace Energo.Domain.Modules.Maintenance;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record WorkOrderSnapshot(Guid Id, long Version, bool Archived,
    Guid BranchId,
    Guid WorkTypeId,
    Guid? PlanId,
    string? OccurrenceKey,
    string Title,
    Guid? AssigneeId,
    Guid? ContractorId,
    DateTimeOffset DueAt,
    WorkState State,
    Guid? SubmittedBy,
    Guid? AcceptedBy,
    decimal? PlannedCost,
    decimal? ActualCost,
    IReadOnlyList<Guid> Attachments,
    IReadOnlyList<ChecklistItem> Checklist, Guid? EquipmentId = null, string? Description = null,
    DateTimeOffset? ScheduledAt = null, Guid? SchemaId = null, IReadOnlyDictionary<Guid, FieldValue>? Fields = null,
    IReadOnlyList<WorkScheduleChange>? ScheduleHistory = null);

public sealed partial class WorkOrder
{
    public WorkOrderSnapshot CaptureState() => new(Id, Version, Archived,
        BranchId,
        WorkTypeId,
        PlanId is null ? null : PlanId,
        OccurrenceKey is null ? null : OccurrenceKey,
        Title,
        AssigneeId,
        ContractorId is null ? null : ContractorId,
        DueAt,
        State,
        SubmittedBy is null ? null : SubmittedBy,
        AcceptedBy is null ? null : AcceptedBy,
        PlannedCost is null ? null : PlannedCost,
        ActualCost is null ? null : ActualCost,
        Rules.Snapshot(Attachments),
        Rules.Snapshot(Checklist), EquipmentId, Description, ScheduledAt, SchemaId, Fields, Rules.Snapshot(ScheduleHistory));
    public static WorkOrder Restore(WorkOrderSnapshot state) => new(state);
    private WorkOrder(WorkOrderSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        BranchId = state.BranchId;
        EquipmentId = state.EquipmentId;
        WorkTypeId = state.WorkTypeId;
        PlanId = state.PlanId is null ? null : state.PlanId;
        OccurrenceKey = state.OccurrenceKey is null ? null : state.OccurrenceKey;
        Title = state.Title;
        Description = state.Description ?? state.Title; ScheduledAt = state.ScheduledAt ?? state.DueAt;
        SchemaId = state.SchemaId;
        ScheduleHistory = Rules.Snapshot(state.ScheduleHistory ?? []);
        Fields = new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, FieldValue>((state.Fields ?? new Dictionary<Guid, FieldValue>()).ToDictionary());
        AssigneeId = state.AssigneeId;
        ContractorId = state.ContractorId is null ? null : state.ContractorId;
        DueAt = state.DueAt;
        State = state.State;
        SubmittedBy = state.SubmittedBy is null ? null : state.SubmittedBy;
        AcceptedBy = state.AcceptedBy is null ? null : state.AcceptedBy;
        PlannedCost = state.PlannedCost is null ? null : state.PlannedCost;
        ActualCost = state.ActualCost is null ? null : state.ActualCost;
        Attachments = Rules.Snapshot(state.Attachments);
        Checklist = Rules.Snapshot(state.Checklist);
    }
}
