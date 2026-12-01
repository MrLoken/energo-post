namespace Energo.Persistence.Models;

public abstract class StorageRow
{
    public Guid Id { get; set; }
    public long Version { get; set; }
    public bool Archived { get; set; }
}

public sealed class RoleAssignmentRow : StorageRow
{
    public long DirectorySequence { get; set; }
    public Guid UserId { get; set; }
    public int Role { get; set; }
    public AccessScopeData Scope { get; set; } = default!;
}

public sealed class AnomalyRow : StorageRow
{
    public long DirectorySequence { get; set; }
    public Guid BranchId { get; set; }
    public Guid? SnapshotId { get; set; }
    public Guid? RunId { get; set; }
    public Guid? RuleId { get; set; }
    public Guid? ResourceId { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public string? InputVersion { get; set; }
    public int? Severity { get; set; }
    public AnomalyMetricData? Metric { get; set; }
    public string RuleCode { get; set; } = default!;
    public AnomalyEvaluationData Evaluation { get; set; } = default!;
    public int State { get; set; }
}

public sealed class AnomalyRuleRow : StorageRow
{
    public long DirectorySequence { get; set; }
    public string Name { get; set; } = default!;
    public int Kind { get; set; }
    public Guid? ResourceId { get; set; }
    public AccessScopeData Scope { get; set; } = default!;
    public decimal Threshold { get; set; }
    public int MinimumHistoryPeriods { get; set; }
    public bool Enabled { get; set; }
}

public sealed class BudgetRow : StorageRow
{
    public Guid BranchId { get; set; }
    public Guid ResourceId { get; set; }
    public PeriodData Period { get; set; } = default!;
    public decimal AmountRubles { get; set; }
}

public sealed class RecommendationRow : StorageRow
{
    public Guid BranchId { get; set; }
    public Guid CalculationSnapshotId { get; set; }
    public string Explanation { get; set; } = default!;
    public SavingEstimateData Estimate { get; set; } = default!;
    public List<Guid> EvidenceIds { get; set; } = default!;
    public string? ExclusionGroup { get; set; }
    public int State { get; set; }
}

public sealed class SavingInitiativeRow : StorageRow
{
    public Guid RecommendationId { get; set; }
    public SavingEstimateData Expected { get; set; } = default!;
    public int State { get; set; }
    public decimal? ActualInvestment { get; set; }
    public SavingAssessmentData? Assessment { get; set; }
}

public sealed class ScriptDefinitionRow : StorageRow
{
    public string Code { get; set; } = default!;
    public string Hash { get; set; } = default!;
    public string LanguageVersion { get; set; } = default!;
    public string HostApiVersion { get; set; } = default!;
    public int State { get; set; }
    public List<int> EntryPoints { get; set; } = default!;
    public List<Guid> QueryIds { get; set; } = default!;
}

public sealed class WorkflowDefinitionRow : StorageRow
{
    public Guid TypeId { get; set; }
    public int State { get; set; }
    public List<WorkflowStateData> States { get; set; } = default!;
    public List<WorkflowTransitionData> Transitions { get; set; } = default!;
}

public sealed class WorkflowInstanceRow : StorageRow
{
    public Guid RecordId { get; set; }
    public Guid TypeId { get; set; }
    public Guid DefinitionId { get; set; }
    public string State { get; set; } = default!;
    public Guid? LastActorId { get; set; }
}

public sealed class CalculationSnapshotRow : StorageRow
{
    public CalculationProvenanceData Provenance { get; set; } = default!;
    public List<ConsumptionSliceData> Consumption { get; set; } = default!;
    public List<MoneyBreakdownData> Costs { get; set; } = default!;
    public bool Published { get; set; }
}

public sealed class AllocationRuleRow : StorageRow
{
    public long DirectorySequence { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public string Reason { get; set; } = "";
    public Guid? SupersedesId { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public Guid PointId { get; set; }
    public EffectivePeriodData Period { get; set; } = default!;
    public int Method { get; set; }
    public List<AllocationRecipientData> Recipients { get; set; } = default!;
    public bool Published { get; set; }
}

public sealed class TariffRow : StorageRow
{
    public long DirectorySequence { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public string Name { get; set; } = default!;
    public List<TariffRateData> Rates { get; set; } = default!;
    public bool Published { get; set; }
}

public sealed class CatalogItemRow : StorageRow
{
    public long DirectorySequence { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public Guid? SchemaId { get; set; }
    public Dictionary<Guid, FieldValueData> Fields { get; set; } = [];
    public Guid CatalogId { get; set; }
    public string Code { get; set; } = default!;
    public string DisplayName { get; set; } = default!;
}

public sealed class ResourceDefinitionRow : StorageRow
{
    public long DirectorySequence { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public string Code { get; set; } = default!;
    public string DisplayName { get; set; } = default!;
    public UnitData BaseUnit { get; set; } = default!;
}

public sealed class EntitySchemaRow : StorageRow
{
    public Guid TypeId { get; set; }
    public int SchemaVersion { get; set; }
    public string DisplayName { get; set; } = default!;
    public int State { get; set; }
    public Dictionary<Guid, FieldDefinitionData> Fields { get; set; } = default!;
}

public sealed class CustomRecordRow : StorageRow
{
    public Guid TypeId { get; set; }
    public Guid SchemaId { get; set; }
    public AccessScopeData Scope { get; set; } = default!;
    public Dictionary<Guid, FieldValueData> Values { get; set; } = default!;
    public List<CustomRecordMigrationData> MigrationHistory { get; set; } = default!;
}

public sealed class StoredFileRow : StorageRow
{
    public Guid OwnerId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = default!;
    public string MediaType { get; set; } = default!;
    public long Length { get; set; }
    public int State { get; set; }
    public string? RejectionReason { get; set; }
}

public sealed class BackgroundJobRow : StorageRow
{
    public Guid SubjectId { get; set; }
    public int State { get; set; }
    public int Progress { get; set; }
    public bool CanCancel { get; set; }
    public Guid? ResultId { get; set; }
    public string? ErrorCode { get; set; }
}

public sealed class ImportBatchRow : StorageRow
{
    public Guid FileId { get; set; }
    public int State { get; set; }
    public long? PreviewInputVersion { get; set; }
    public Guid? PreviewId { get; set; }
    public List<ImportRowData> Rows { get; set; } = default!;
    public List<int> CommittedRows { get; set; } = default!;
}

public sealed class RecognitionDraftRow : StorageRow
{
    public Guid FileId { get; set; }
    public Dictionary<string, RecognizedFieldData> Fields { get; set; } = default!;
    public Dictionary<string, string>? ConfirmedValues { get; set; }
    public Guid? ConfirmedBy { get; set; }
}

public sealed class MaintenancePlanRow : StorageRow
{
    public Guid? EquipmentId { get; set; }
    public Guid BranchId { get; set; }
    public TimelineData<RecurrenceData> Schedule { get; set; } = default!;
}

public sealed class ContractorRow : StorageRow
{
    public string Name { get; set; } = default!;
    public string Contact { get; set; } = default!;
}

public sealed class NotificationRow : StorageRow
{
    public long DirectorySequence { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public Guid RecipientId { get; set; }
    public Guid RelatedEntityId { get; set; }
    public string Message { get; set; } = default!;
    public DateTimeOffset? ReadAt { get; set; }
}

public sealed class WorkOrderRow : StorageRow
{
    public List<WorkScheduleChangeData> ScheduleHistory { get; set; } = [];
    public long DirectorySequence { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public string Description { get; set; } = "";
    public DateTimeOffset ScheduledAt { get; set; }
    public Guid? SchemaId { get; set; }
    public Dictionary<Guid, FieldValueData> Fields { get; set; } = [];
    public Guid? EquipmentId { get; set; }
    public Guid BranchId { get; set; }
    public Guid WorkTypeId { get; set; }
    public Guid? PlanId { get; set; }
    public string? OccurrenceKey { get; set; }
    public string Title { get; set; } = default!;
    public Guid? AssigneeId { get; set; }
    public Guid? ContractorId { get; set; }
    public DateTimeOffset DueAt { get; set; }
    public int State { get; set; }
    public Guid? SubmittedBy { get; set; }
    public Guid? AcceptedBy { get; set; }
    public decimal? PlannedCost { get; set; }
    public decimal? ActualCost { get; set; }
    public List<Guid> Attachments { get; set; } = default!;
    public List<ChecklistItemData> Checklist { get; set; } = default!;
}

public sealed class MeterRow : StorageRow
{
    public long DirectorySequence { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public string? Manufacturer { get; set; }
    public string? Model { get; set; }
    public DateOnly? InitialVerificationDueOn { get; set; }
    public List<Guid> FileIds { get; set; } = [];
    public string SerialNumber { get; set; } = default!;
    public Guid ResourceId { get; set; }
    public List<RegisterDefinitionData> Registers { get; set; } = default!;
    public List<VerificationData> Verifications { get; set; } = default!;
}

public sealed class InstallationRow : StorageRow
{
    public long DirectorySequence { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public List<RegisterDefinitionData> Registers { get; set; } = [];
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public Guid MeterId { get; set; }
    public Guid PointId { get; set; }
    public EffectivePeriodData Period { get; set; } = default!;
    public TimelineData<decimal> Coefficient { get; set; } = default!;
    public Dictionary<Guid, decimal> InitialValues { get; set; } = default!;
    public Dictionary<Guid, decimal>? FinalValues { get; set; }
    public List<RegisterEventData> RegisterEvents { get; set; } = default!;
}

public sealed class ReadingRow : StorageRow
{
    public DateTimeOffset? AcceptedAt { get; set; }
    public decimal? AcceptedValue { get; set; }
    public Guid InstallationId { get; set; }
    public Guid RegisterId { get; set; }
    public EffectivePeriodData InstallationPeriod { get; set; } = default!;
    public List<ObservationRevisionData> Revisions { get; set; } = default!;
}

public sealed class MeteringPointRow : StorageRow
{
    public long DirectorySequence { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public string? Name { get; set; }
    public Guid? UnitId { get; set; }
    public Dictionary<Guid, FieldValueData> Fields { get; set; } = [];
    public Guid ResourceId { get; set; }
    public Guid? ParentId { get; set; }
    public int Purpose { get; set; }
    public List<Guid> BranchIds { get; set; } = default!;
    public TimelineData<int> Source { get; set; } = default!;
}

public sealed class PeriodObservationRow : StorageRow
{
    public DateTimeOffset? AcceptedFrom { get; set; }
    public DateTimeOffset? AcceptedTo { get; set; }
    public string? AcceptedZone { get; set; }
    public Guid OwnerId { get; set; }
    public Guid UnitId { get; set; }
    public int Kind { get; set; }
    public List<PeriodObservationRevisionData> Revisions { get; set; } = default!;
}

public sealed class BranchRow : StorageRow
{
    public long DirectorySequence { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public DateOnly? OperationFrom { get; set; }
    public DateOnly? OperationTo { get; set; }
    public Guid? SchemaId { get; set; }
    public Dictionary<Guid, FieldValueData> Fields { get; set; } = [];
    public string Code { get; set; } = default!;
    public string Name { get; set; } = default!;
    public AddressData Address { get; set; } = default!;
    public Guid TypeId { get; set; }
    public int Floors { get; set; }
    public List<Guid> ResponsibleUserIds { get; set; } = default!;
    public List<Guid> PhotoFileIds { get; set; } = default!;
    public List<Guid> DocumentFileIds { get; set; } = default!;
    public TimelineData<BranchParametersData> Parameters { get; set; } = default!;
}

public sealed class SpaceRow : StorageRow
{
    public long DirectorySequence { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public Guid? SchemaId { get; set; }
    public Dictionary<Guid, FieldValueData> Fields { get; set; } = [];
    public Guid BranchId { get; set; }
    public string Name { get; set; } = default!;
    public int Floor { get; set; }
    public TimelineData<decimal> Area { get; set; } = default!;
}

public sealed class EquipmentRow : StorageRow
{
    public long DirectorySequence { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public Guid? SchemaId { get; set; }
    public Dictionary<Guid, FieldValueData> Fields { get; set; } = [];
    public List<Guid> FileIds { get; set; } = [];
    public Guid BranchId { get; set; }
    public Guid? SpaceId { get; set; }
    public Guid TypeId { get; set; }
    public string Name { get; set; } = default!;
    public string? SerialNumber { get; set; }
    public DateOnly? InstalledOn { get; set; }
}

public sealed class FloorPlanRow : StorageRow
{
    public Guid BranchId { get; set; }
    public Guid FileId { get; set; }
    public List<EquipmentMarkerData> Markers { get; set; } = default!;
}

public sealed class RegionRow : StorageRow
{
    public long DirectorySequence { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public string Code { get; set; } = default!;
    public string Name { get; set; } = default!;
}
