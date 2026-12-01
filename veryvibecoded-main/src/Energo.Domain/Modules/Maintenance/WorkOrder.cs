using Energo.Domain.Common;
using Energo.Domain.Modules.Customization;
using System.Collections.ObjectModel;
namespace Energo.Domain.Modules.Maintenance;

public enum WorkState { Planned, InProgress, AwaitingAcceptance, Accepted, Cancelled }
public sealed record ChecklistItem(Guid Id, string Label, bool Required, bool Completed, string? Comment = null);
public sealed record WorkScheduleChange(DateTimeOffset PreviousStart, DateTimeOffset PreviousDue, DateTimeOffset ScheduledAt,
    DateTimeOffset DueAt, Guid ActorId, DateTimeOffset At, string Reason);
public sealed partial class WorkOrder : AggregateRoot
{
    public Guid BranchId { get; }
    public Guid? EquipmentId { get; }
    public Guid WorkTypeId { get; }
    public Guid? PlanId { get; }
    public string? OccurrenceKey { get; }
    public string Title { get; }
    public Guid? AssigneeId { get; private set; }
    public Guid? ContractorId { get; private set; }
    public string Description { get; }
    public DateTimeOffset ScheduledAt { get; private set; }
    public IReadOnlyList<WorkScheduleChange> ScheduleHistory { get; private set; } = [];
    public Guid? SchemaId { get; }
    public IReadOnlyDictionary<Guid, FieldValue> Fields { get; }
    public DateTimeOffset DueAt { get; private set; }
    public WorkState State { get; private set; }
    public Guid? SubmittedBy { get; private set; }
    public Guid? AcceptedBy { get; private set; }
    public decimal? PlannedCost { get; }
    public decimal? ActualCost { get; private set; }
    public IReadOnlyList<Guid> Attachments { get; private set; } = [];
    public IReadOnlyList<ChecklistItem> Checklist { get; private set; }
    public WorkOrder(Guid id, Guid branchId, Guid workTypeId, string title, Guid? assigneeId, DateTimeOffset dueAt, IEnumerable<ChecklistItem> checklist,
        Guid? contractorId = null, decimal? plannedCost = null, Guid? planId = null, string? occurrenceKey = null, Guid? equipmentId = null,
        string? description = null, DateTimeOffset? scheduledAt = null, Guid? schemaId = null, IReadOnlyDictionary<Guid, FieldValue>? fields = null) : base(id)
    {
        EquipmentId = equipmentId is { } equipment ? Rules.Id(equipment) : null;
        BranchId = Rules.Id(branchId); WorkTypeId = Rules.Id(workTypeId); Title = Rules.Text(title); AssigneeId = assigneeId is { } a ? Rules.Id(a) : null; DueAt = dueAt.ToUniversalTime();
        Description = Rules.Text(description ?? title, 10000); ScheduledAt = (scheduledAt ?? dueAt).ToUniversalTime();
        Rules.Require(ScheduledAt <= DueAt, "invalidSchedule", "Scheduled time must not exceed the deadline.");
        SchemaId = schemaId is { } schema ? Rules.Id(schema) : null;
        Fields = new ReadOnlyDictionary<Guid, FieldValue>((fields ?? new Dictionary<Guid, FieldValue>()).ToDictionary());
        ContractorId = contractorId is { } c ? Rules.Id(c) : null; PlannedCost = plannedCost is { } cost ? Rules.NonNegative(Rules.Decimal(cost)) : null;
        PlanId = planId is { } p ? Rules.Id(p) : null; OccurrenceKey = occurrenceKey;
        Rules.Require(planId.HasValue == (occurrenceKey is not null), "invalidOccurrence", "Generated work requires a plan and occurrence key.");
        Checklist = Rules.Snapshot(checklist.Select(x => new ChecklistItem(Rules.Id(x.Id), Rules.Text(x.Label), x.Required, false)));
        Rules.Require(Checklist.Count <= 200 && Checklist.Select(x => x.Id).Distinct().Count() == Checklist.Count, "duplicateChecklistItem", "Checklist IDs must be unique and at most 200.");
    }
    public bool IsOverdue(DateTimeOffset now) => State is not (WorkState.Accepted or WorkState.Cancelled) && DueAt < now;
    public void Start(ChangeContext context)
    { EnsureChange(context); RequireState(WorkState.Planned); State = WorkState.InProgress; Changed("workStarted", context); }
    public void Check(Guid itemId, bool completed, ChangeContext context)
    {
        EnsureChange(context); RequireState(WorkState.InProgress);
        Rules.Require(Checklist.Any(x => x.Id == itemId), "unknownChecklistItem", "Unknown checklist item.");
        Checklist = Rules.Snapshot(Checklist.Select(x => x.Id == itemId ? x with { Completed = completed } : x)); Changed("checklistUpdated", context);
    }
    public void Submit(decimal? actualCost, IEnumerable<Guid> verifiedAttachments, ChangeContext context)
    {
        EnsureChange(context); RequireState(WorkState.InProgress);
        Rules.Require(Checklist.All(x => !x.Required || x.Completed), "incompleteChecklist", "Complete mandatory checklist items.");
        var cost = actualCost is { } c ? Rules.NonNegative(Rules.Decimal(c)) : (decimal?)null; var files = Rules.Ids(verifiedAttachments);
        ActualCost = cost; Attachments = files; SubmittedBy = context.ActorId; State = WorkState.AwaitingAcceptance; Changed("workSubmitted", context);
    }
    public void Accept(ChangeContext context)
    {
        EnsureChange(context); RequireState(WorkState.AwaitingAcceptance);
        Rules.Require(SubmittedBy != context.ActorId, "separationOfDuties", "Submitter cannot accept own work.");
        AcceptedBy = context.ActorId; State = WorkState.Accepted; Changed("workAccepted", context);
    }
    public void Return(ChangeContext context)
    { EnsureChange(context); RequireState(WorkState.AwaitingAcceptance); State = WorkState.InProgress; Changed("workReturned", context); }
    public void Cancel(ChangeContext context)
    { EnsureChange(context); Rules.Require(State is not (WorkState.Accepted or WorkState.Cancelled), "invalidState", "Terminal work cannot be cancelled."); State = WorkState.Cancelled; Changed("workCancelled", context); }
    public void Reschedule(DateTimeOffset dueAt, ChangeContext context)
        => Reschedule(ScheduledAt, dueAt, context);
    public void Reschedule(DateTimeOffset scheduledAt, DateTimeOffset dueAt, ChangeContext context)
    {
        EnsureChange(context); RequireEditable();
        Rules.Require(scheduledAt <= dueAt, "invalidSchedule", "Scheduled time must not exceed the deadline.");
        ScheduleHistory = Rules.Snapshot(ScheduleHistory.Append(new WorkScheduleChange(ScheduledAt, DueAt, scheduledAt.ToUniversalTime(),
            dueAt.ToUniversalTime(), context.ActorId, context.At, context.Reason)));
        ScheduledAt = scheduledAt.ToUniversalTime(); DueAt = dueAt.ToUniversalTime(); Changed("workRescheduled", context);
    }
    public void Assign(Guid assigneeId, ChangeContext context)
        => Assign(assigneeId, ContractorId, context);
    public void Assign(Guid? assigneeId, Guid? contractorId, ChangeContext context)
    {
        EnsureChange(context); RequireEditable();
        var assignee = assigneeId is { } a ? Rules.Id(a) : (Guid?)null;
        var contractor = contractorId is { } c ? Rules.Id(c) : (Guid?)null;
        AssigneeId = assignee; ContractorId = contractor; Changed("workAssigned", context);
    }
    public void Submit(IReadOnlyDictionary<Guid, bool> answers, decimal? actualCost, IEnumerable<Guid> files, ChangeContext context,
        IReadOnlyDictionary<Guid, string?>? comments = null)
    {
        EnsureChange(context); RequireState(WorkState.InProgress);
        Rules.Require(answers.Count == Checklist.Count && Checklist.All(x => answers.ContainsKey(x.Id)), "invalidChecklist", "Provide exactly one answer for every checklist item.");
        Rules.Require(comments is null || comments.Keys.All(answers.ContainsKey), "invalidChecklist", "Unknown comment item.");
        var checklist = Rules.Snapshot(Checklist.Select(x => x with { Completed = answers[x.Id],
            Comment = comments?.GetValueOrDefault(x.Id) is { } text ? Rules.Text(text) : null }));
        Rules.Require(checklist.All(x => !x.Required || x.Completed), "incompleteChecklist", "Complete mandatory checklist items.");
        var cost = actualCost is { } c ? Rules.NonNegative(Rules.Decimal(c)) : (decimal?)null;
        var attachments = Rules.Ids(files);
        Checklist = checklist; ActualCost = cost; Attachments = attachments; SubmittedBy = context.ActorId;
        State = WorkState.AwaitingAcceptance; Changed("workSubmitted", context);
    }
    public void Retire(ChangeContext context)
    {
        EnsureChange(context);
        Rules.Require(State is WorkState.Accepted or WorkState.Cancelled, "invalidState", "Only terminal work can be archived.");
        Archive(context);
    }
    private void RequireState(WorkState state) => Rules.Require(State == state, "invalidState", "Invalid work transition.");
    private void RequireEditable() => Rules.Require(State is WorkState.Planned or WorkState.InProgress, "invalidState", "Only planned/in-progress work can change.");
}
