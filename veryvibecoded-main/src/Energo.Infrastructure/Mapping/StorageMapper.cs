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
using Energo.Persistence.Models;
namespace Energo.Infrastructure.Mapping;

public static partial class StorageMapper
{
    public static RoleAssignmentRow ToRow(RoleAssignment aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            UserId = state.UserId,
            Role = (int)state.Role,
            Scope = ToData(state.Scope),
        };
    }
    public static RoleAssignment FromRow(RoleAssignmentRow row) => RoleAssignment.Restore(new(row.Id, row.Version, row.Archived,
        row.UserId,
        Rules.EnumValue((Role)row.Role),
        FromData(row.Scope)));

    public static AnomalyRow ToRow(Anomaly aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            BranchId = state.BranchId,
            SnapshotId = state.SnapshotId,
            RunId = state.Evidence?.RunId,
            RuleId = state.Evidence?.RuleId,
            ResourceId = state.Evidence?.ResourceId,
            From = state.Evidence?.Period.From,
            To = state.Evidence?.Period.To,
            Severity = state.Evidence is { } evidence ? (int)evidence.Severity : null,
            InputVersion = state.Evidence?.Metric.InputVersion,
            Metric = state.Evidence?.Metric is { } metric ? new(metric.Value, metric.Unit, metric.Reason, metric.Coverage,
                metric.EstimatedShare, metric.MissingReasons, metric.AlgorithmVersion, metric.CalculatedAt) : null,
            RuleCode = state.RuleCode,
            Evaluation = ToData(state.Evaluation),
            State = (int)state.State,
        };
    }
    public static Anomaly FromRow(AnomalyRow row) => Anomaly.Restore(new(row.Id, row.Version, row.Archived,
        row.BranchId,
        row.SnapshotId,
        row.RuleCode,
        FromData(row.Evaluation),
        Rules.EnumValue((AnomalyState)row.State),
        row.Metric is { } metric ? new(row.RuleId!.Value, row.RunId!.Value, row.ResourceId!.Value,
            new(row.From!.Value, row.To!.Value), Rules.EnumValue((AnomalySeverity)row.Severity!.Value),
            new(metric.Value, metric.Unit, metric.Reason, metric.Coverage, metric.EstimatedShare, metric.MissingReasons,
                row.InputVersion!, metric.AlgorithmVersion, metric.CalculatedAt)) : null));

    public static AnomalyRuleRow ToRow(AnomalyRule rule) => new()
    {
        Id = rule.Id, Version = rule.Version, Archived = rule.Archived, Name = rule.Settings.Name, Kind = (int)rule.Settings.Kind,
        ResourceId = rule.Settings.ResourceId, Scope = ToData(rule.Settings.Scope), Threshold = rule.Settings.Threshold,
        MinimumHistoryPeriods = rule.Settings.MinimumHistoryPeriods, Enabled = rule.Settings.Enabled
    };

    public static AnomalyRule FromRow(AnomalyRuleRow row) => AnomalyRule.Restore(row.Id, row.Version, row.Archived,
        new(row.Name, Rules.EnumValue((AnomalyRuleKind)row.Kind), row.ResourceId, FromData(row.Scope), row.Threshold,
            row.MinimumHistoryPeriods, row.Enabled));

    public static BudgetRow ToRow(Budget aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            BranchId = state.BranchId,
            ResourceId = state.ResourceId,
            Period = ToData(state.Period),
            AmountRubles = state.AmountRubles,
        };
    }
    public static Budget FromRow(BudgetRow row) => Budget.Restore(new(row.Id, row.Version, row.Archived,
        row.BranchId,
        row.ResourceId,
        FromData(row.Period),
        row.AmountRubles));

    public static RecommendationRow ToRow(Recommendation aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            BranchId = state.BranchId,
            CalculationSnapshotId = state.CalculationSnapshotId,
            Explanation = state.Explanation,
            Estimate = ToData(state.Estimate),
            EvidenceIds = state.EvidenceIds.Select(item => item).ToList(),
            ExclusionGroup = state.ExclusionGroup is null ? null : state.ExclusionGroup,
            State = (int)state.State,
        };
    }
    public static Recommendation FromRow(RecommendationRow row) => Recommendation.Restore(new(row.Id, row.Version, row.Archived,
        row.BranchId,
        row.CalculationSnapshotId,
        row.Explanation,
        FromData(row.Estimate),
        row.EvidenceIds.Select(item => item).ToList(),
        row.ExclusionGroup is null ? null : row.ExclusionGroup,
        Rules.EnumValue((RecommendationState)row.State)));

    public static SavingInitiativeRow ToRow(SavingInitiative aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            RecommendationId = state.RecommendationId,
            Expected = ToData(state.Expected),
            State = (int)state.State,
            ActualInvestment = state.ActualInvestment is null ? null : state.ActualInvestment.Value,
            Assessment = state.Assessment is null ? null : ToData(state.Assessment),
        };
    }
    public static SavingInitiative FromRow(SavingInitiativeRow row) => SavingInitiative.Restore(new(row.Id, row.Version, row.Archived,
        row.RecommendationId,
        FromData(row.Expected),
        Rules.EnumValue((InitiativeState)row.State),
        row.ActualInvestment is null ? null : row.ActualInvestment.Value,
        row.Assessment is null ? null : FromData(row.Assessment)));

    public static ScriptDefinitionRow ToRow(ScriptDefinition aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            Code = state.Code,
            Hash = state.Hash,
            LanguageVersion = state.LanguageVersion,
            HostApiVersion = state.HostApiVersion,
            State = (int)state.State,
            EntryPoints = state.EntryPoints.Select(item => (int)item).ToList(),
            QueryIds = state.QueryIds.Select(item => item).ToList(),
        };
    }
    public static ScriptDefinition FromRow(ScriptDefinitionRow row) => ScriptDefinition.Restore(new(row.Id, row.Version, row.Archived,
        row.Code,
        row.Hash,
        row.LanguageVersion,
        row.HostApiVersion,
        Rules.EnumValue((ScriptState)row.State),
        row.EntryPoints.Select(item => Rules.EnumValue((ScriptEntryPoint)item)).ToList(),
        row.QueryIds.Select(item => item).ToList()));

    public static WorkflowDefinitionRow ToRow(WorkflowDefinition aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            TypeId = state.TypeId,
            State = (int)state.State,
            States = state.States.Select(item => ToData(item)).ToList(),
            Transitions = state.Transitions.Select(item => ToData(item)).ToList(),
        };
    }
    public static WorkflowDefinition FromRow(WorkflowDefinitionRow row) => WorkflowDefinition.Restore(new(row.Id, row.Version, row.Archived,
        row.TypeId,
        Rules.EnumValue((DefinitionState)row.State),
        row.States.Select(item => FromData(item)).ToList(),
        row.Transitions.Select(item => FromData(item)).ToList()));

    public static WorkflowInstanceRow ToRow(WorkflowInstance aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            RecordId = state.RecordId,
            TypeId = state.TypeId,
            DefinitionId = state.DefinitionId,
            State = state.State,
            LastActorId = state.LastActorId is null ? null : state.LastActorId.Value,
        };
    }
    public static WorkflowInstance FromRow(WorkflowInstanceRow row) => WorkflowInstance.Restore(new(row.Id, row.Version, row.Archived,
        row.RecordId,
        row.TypeId,
        row.DefinitionId,
        row.State,
        row.LastActorId is null ? null : row.LastActorId.Value));

    public static CalculationSnapshotRow ToRow(CalculationSnapshot aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            Provenance = ToData(state.Provenance),
            Consumption = state.Consumption.Select(item => ToData(item)).ToList(),
            Costs = state.Costs.Select(item => ToData(item)).ToList(),
            Published = state.Published,
        };
    }
    public static CalculationSnapshot FromRow(CalculationSnapshotRow row) => CalculationSnapshot.Restore(new(row.Id, row.Version, row.Archived,
        FromData(row.Provenance),
        row.Consumption.Select(item => FromData(item)).ToList(),
        row.Costs.Select(item => FromData(item)).ToList(),
        row.Published));

    public static AllocationRuleRow ToRow(AllocationRule aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            PointId = state.PointId,
            Period = ToData(state.Period),
            EffectiveFrom = state.Period.From, EffectiveTo = state.Period.To,
            Method = (int)state.Method,
            Recipients = state.Recipients.Select(item => ToData(item)).ToList(),
            Published = state.Published,
            Reason = state.Reason,
            SupersedesId = state.SupersedesId,
        };
    }
    public static AllocationRule FromRow(AllocationRuleRow row) => AllocationRule.Restore(new(row.Id, row.Version, row.Archived,
        row.PointId,
        FromData(row.Period),
        Rules.EnumValue((AllocationMethod)row.Method),
        row.Recipients.Select(item => FromData(item)).ToList(),
        row.Published, row.Reason, row.SupersedesId));

    public static TariffAssignmentRow ToRow(TariffAssignmentRevision aggregate)
    {
        var state = aggregate.CaptureState();
        var value = state.Assignment;
        return new()
        {
            Id = value.Id, Version = state.Version, Archived = state.Archived, PointId = value.PointId,
            TariffId = value.TariffId, ResourceId = value.ResourceId, Zone = value.Zone,
            EffectiveFrom = value.Period.From, EffectiveTo = value.Period.To,
            Reason = state.Reason, SupersedesId = state.SupersedesId
        };
    }

    public static TariffAssignmentRevision FromRow(TariffAssignmentRow row) => TariffAssignmentRevision.Restore(new(
        new(row.Id, row.PointId, row.TariffId, row.ResourceId, row.Zone, new(row.EffectiveFrom, row.EffectiveTo)),
        row.Version, row.Archived, row.Reason, row.SupersedesId));

    public static TariffRow ToRow(Tariff aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            Name = state.Name,
            Rates = state.Rates.Select(item => ToData(item)).ToList(),
            Published = state.Published,
        };
    }
    public static Tariff FromRow(TariffRow row) => Tariff.Restore(new(row.Id, row.Version, row.Archived,
        row.Name,
        row.Rates.Select(item => FromData(item)).ToList(),
        row.Published));

    public static CatalogItemRow ToRow(CatalogItem aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            CatalogId = state.CatalogId,
            Code = state.Code,
            DisplayName = state.DisplayName,
            SchemaId = state.SchemaId,
            Fields = state.Fields?.ToDictionary(x => x.Key, x => ToData(x.Value)) ?? [],
        };
    }
    public static CatalogItem FromRow(CatalogItemRow row) => CatalogItem.Restore(new(row.Id, row.Version, row.Archived,
        row.CatalogId,
        row.Code,
        row.DisplayName, row.SchemaId, row.Fields.ToDictionary(x => x.Key, x => FromData(x.Value))));

    public static ResourceDefinitionRow ToRow(ResourceDefinition aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            Code = state.Code,
            DisplayName = state.DisplayName,
            BaseUnit = ToData(state.BaseUnit),
        };
    }
    public static ResourceDefinition FromRow(ResourceDefinitionRow row) => ResourceDefinition.Restore(new(row.Id, row.Version, row.Archived,
        row.Code,
        row.DisplayName,
        FromData(row.BaseUnit)));

    public static EntitySchemaRow ToRow(EntitySchema aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            TypeId = state.TypeId,
            SchemaVersion = state.SchemaVersion,
            DisplayName = state.DisplayName,
            State = (int)state.State,
            Fields = state.Fields.ToDictionary(pair => pair.Key, pair => ToData(pair.Value)),
        };
    }
    public static EntitySchema FromRow(EntitySchemaRow row) => EntitySchema.Restore(new(row.Id, row.Version, row.Archived,
        row.TypeId,
        row.SchemaVersion,
        row.DisplayName,
        Rules.EnumValue((DefinitionState)row.State),
        row.Fields.ToDictionary(pair => pair.Key, pair => FromData(pair.Value))));

    public static CustomRecordRow ToRow(CustomRecord aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            TypeId = state.TypeId,
            SchemaId = state.SchemaId,
            Scope = ToData(state.Scope),
            Values = state.Values.ToDictionary(pair => pair.Key, pair => ToData(pair.Value)),
            MigrationHistory = state.MigrationHistory.Select(item => ToData(item)).ToList(),
        };
    }
    public static CustomRecord FromRow(CustomRecordRow row) => CustomRecord.Restore(new(row.Id, row.Version, row.Archived,
        row.TypeId,
        row.SchemaId,
        FromData(row.Scope),
        row.Values.ToDictionary(pair => pair.Key, pair => FromData(pair.Value)),
        row.MigrationHistory.Select(item => FromData(item)).ToList()));

    public static StoredFileRow ToRow(StoredFile aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            OwnerId = state.OwnerId,
            BranchId = state.BranchId,
            Name = state.Name,
            MediaType = state.MediaType,
            Length = state.Length,
            State = (int)state.State,
            RejectionReason = state.RejectionReason is null ? null : state.RejectionReason,
        };
    }
    public static StoredFile FromRow(StoredFileRow row) => StoredFile.Restore(new(row.Id, row.Version, row.Archived,
        row.OwnerId,
        row.BranchId,
        row.Name,
        row.MediaType,
        row.Length,
        Rules.EnumValue((FileState)row.State),
        row.RejectionReason is null ? null : row.RejectionReason));

    public static BackgroundJobRow ToRow(BackgroundJob aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            SubjectId = state.SubjectId,
            State = (int)state.State,
            Progress = state.Progress,
            CanCancel = state.CanCancel,
            ResultId = state.ResultId is null ? null : state.ResultId.Value,
            ErrorCode = state.ErrorCode is null ? null : state.ErrorCode,
        };
    }
    public static BackgroundJob FromRow(BackgroundJobRow row) => BackgroundJob.Restore(new(row.Id, row.Version, row.Archived,
        row.SubjectId,
        Rules.EnumValue((JobState)row.State),
        row.Progress,
        row.CanCancel,
        row.ResultId is null ? null : row.ResultId.Value,
        row.ErrorCode is null ? null : row.ErrorCode));

    public static ImportBatchRow ToRow(ImportBatch aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            FileId = state.FileId,
            State = (int)state.State,
            PreviewInputVersion = state.PreviewInputVersion is null ? null : state.PreviewInputVersion.Value,
            PreviewId = state.PreviewId is null ? null : state.PreviewId.Value,
            Rows = state.Rows.Select(item => ToData(item)).ToList(),
            CommittedRows = state.CommittedRows.Select(item => item).ToList(),
        };
    }
    public static ImportBatch FromRow(ImportBatchRow row) => ImportBatch.Restore(new(row.Id, row.Version, row.Archived,
        row.FileId,
        Rules.EnumValue((ImportState)row.State),
        row.PreviewInputVersion is null ? null : row.PreviewInputVersion.Value,
        row.PreviewId is null ? null : row.PreviewId.Value,
        row.Rows.Select(item => FromData(item)).ToList(),
        row.CommittedRows.Select(item => item).ToList()));

    public static RecognitionDraftRow ToRow(RecognitionDraft aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            FileId = state.FileId,
            Fields = state.Fields.ToDictionary(pair => pair.Key, pair => ToData(pair.Value)),
            ConfirmedValues = state.ConfirmedValues is null ? null : state.ConfirmedValues.ToDictionary(pair => pair.Key, pair => pair.Value),
            ConfirmedBy = state.ConfirmedBy is null ? null : state.ConfirmedBy.Value,
        };
    }
    public static RecognitionDraft FromRow(RecognitionDraftRow row) => RecognitionDraft.Restore(new(row.Id, row.Version, row.Archived,
        row.FileId,
        row.Fields.ToDictionary(pair => pair.Key, pair => FromData(pair.Value)),
        row.ConfirmedValues is null ? null : row.ConfirmedValues.ToDictionary(pair => pair.Key, pair => pair.Value),
        row.ConfirmedBy is null ? null : row.ConfirmedBy.Value));

    public static MaintenancePlanRow ToRow(MaintenancePlan aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            BranchId = state.BranchId,
            EquipmentId = state.EquipmentId,
            Schedule = ToTimeline(state.Schedule, value => ToData(value)),
        };
    }
    public static MaintenancePlan FromRow(MaintenancePlanRow row) => MaintenancePlan.Restore(new(row.Id, row.Version, row.Archived,
        row.BranchId,
        FromTimeline(row.Schedule, value => FromData(value)), row.EquipmentId));

    public static ContractorRow ToRow(Contractor aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            Name = state.Name,
            Contact = state.Contact,
        };
    }
    public static Contractor FromRow(ContractorRow row) => Contractor.Restore(new(row.Id, row.Version, row.Archived,
        row.Name,
        row.Contact));

    public static NotificationRow ToRow(Notification aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            RecipientId = state.RecipientId,
            RelatedEntityId = state.RelatedEntityId,
            Message = state.Message,
            ReadAt = state.ReadAt is null ? null : state.ReadAt.Value,
        };
    }
    public static Notification FromRow(NotificationRow row) => Notification.Restore(new(row.Id, row.Version, row.Archived,
        row.RecipientId,
        row.RelatedEntityId,
        row.Message,
        row.ReadAt is null ? null : row.ReadAt.Value));

    public static WorkOrderRow ToRow(WorkOrder aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            Description = state.Description ?? state.Title, ScheduledAt = state.ScheduledAt ?? state.DueAt, SchemaId = state.SchemaId,
            ScheduleHistory = (state.ScheduleHistory ?? []).Select(x => new WorkScheduleChangeData(x.PreviousStart, x.PreviousDue, x.ScheduledAt, x.DueAt, x.ActorId, x.At, x.Reason)).ToList(),
            Fields = (state.Fields ?? new Dictionary<Guid, FieldValue>()).ToDictionary(x => x.Key, x => ToData(x.Value)),
            BranchId = state.BranchId,
            EquipmentId = state.EquipmentId,
            WorkTypeId = state.WorkTypeId,
            PlanId = state.PlanId is null ? null : state.PlanId.Value,
            OccurrenceKey = state.OccurrenceKey is null ? null : state.OccurrenceKey,
            Title = state.Title,
            AssigneeId = state.AssigneeId,
            ContractorId = state.ContractorId is null ? null : state.ContractorId.Value,
            DueAt = state.DueAt,
            State = (int)state.State,
            SubmittedBy = state.SubmittedBy is null ? null : state.SubmittedBy.Value,
            AcceptedBy = state.AcceptedBy is null ? null : state.AcceptedBy.Value,
            PlannedCost = state.PlannedCost is null ? null : state.PlannedCost.Value,
            ActualCost = state.ActualCost is null ? null : state.ActualCost.Value,
            Attachments = state.Attachments.Select(item => item).ToList(),
            Checklist = state.Checklist.Select(item => ToData(item)).ToList(),
        };
    }
    public static WorkOrder FromRow(WorkOrderRow row) => WorkOrder.Restore(new(row.Id, row.Version, row.Archived,
        row.BranchId,
        row.WorkTypeId,
        row.PlanId is null ? null : row.PlanId.Value,
        row.OccurrenceKey is null ? null : row.OccurrenceKey,
        row.Title,
        row.AssigneeId,
        row.ContractorId is null ? null : row.ContractorId.Value,
        row.DueAt,
        Rules.EnumValue((WorkState)row.State),
        row.SubmittedBy is null ? null : row.SubmittedBy.Value,
        row.AcceptedBy is null ? null : row.AcceptedBy.Value,
        row.PlannedCost is null ? null : row.PlannedCost.Value,
        row.ActualCost is null ? null : row.ActualCost.Value,
        row.Attachments.Select(item => item).ToList(),
        row.Checklist.Select(item => FromData(item)).ToList(), row.EquipmentId, row.Description, row.ScheduledAt, row.SchemaId,
        row.Fields.ToDictionary(x => x.Key, x => FromData(x.Value)),
        row.ScheduleHistory.Select(x => new WorkScheduleChange(x.PreviousStart, x.PreviousDue, x.ScheduledAt, x.DueAt, x.ActorId, x.At, x.Reason)).ToList()));

    public static MeterRow ToRow(Meter aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            SerialNumber = state.SerialNumber,
            ResourceId = state.ResourceId,
            Registers = state.Registers.Select(item => ToData(item)).ToList(),
            Verifications = state.Verifications.Select(item => ToData(item)).ToList(),
            Manufacturer = state.Manufacturer,
            Model = state.Model,
            InitialVerificationDueOn = state.InitialVerificationDueOn,
            FileIds = state.FileIds?.ToList() ?? [],
        };
    }
    public static Meter FromRow(MeterRow row) => Meter.Restore(new(row.Id, row.Version, row.Archived,
        row.SerialNumber,
        row.ResourceId,
        row.Registers.Select(item => FromData(item)).ToList(),
        row.Verifications.Select(item => FromData(item)).ToList(), row.Manufacturer, row.Model, row.InitialVerificationDueOn, row.FileIds));

    public static InstallationRow ToRow(Installation aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            MeterId = state.MeterId,
            PointId = state.PointId,
            Period = ToData(state.Period),
            EffectiveFrom = state.Period.From, EffectiveTo = state.Period.To,
            Coefficient = ToTimeline(state.Coefficient, value => value),
            InitialValues = state.InitialValues.ToDictionary(pair => pair.Key, pair => pair.Value),
            FinalValues = state.FinalValues is null ? null : state.FinalValues.ToDictionary(pair => pair.Key, pair => pair.Value),
            RegisterEvents = state.RegisterEvents.Select(item => ToData(item)).ToList(),
            Registers = state.Registers?.Select(item => ToData(item)).ToList() ?? [],
        };
    }
    public static Installation FromRow(InstallationRow row) => Installation.Restore(new(row.Id, row.Version, row.Archived,
        row.MeterId,
        row.PointId,
        FromData(row.Period),
        FromTimeline(row.Coefficient, value => value),
        row.InitialValues.ToDictionary(pair => pair.Key, pair => pair.Value),
        row.FinalValues is null ? null : row.FinalValues.ToDictionary(pair => pair.Key, pair => pair.Value),
        row.RegisterEvents.Select(item => FromData(item)).ToList(),
        row.Registers.Select(item => FromData(item)).ToList()));

    public static ReadingRow ToRow(Reading aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            AcceptedAt = aggregate.Active?.MeasuredAt, AcceptedValue = aggregate.Active?.Value,
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            InstallationId = state.InstallationId,
            RegisterId = state.RegisterId,
            InstallationPeriod = ToData(state.InstallationPeriod),
            Revisions = state.Revisions.Select(item => ToData(item)).ToList(),
        };
    }
    public static Reading FromRow(ReadingRow row) => Reading.Restore(new(row.Id, row.Version, row.Archived,
        row.InstallationId,
        row.RegisterId,
        FromData(row.InstallationPeriod),
        row.Revisions.Select(item => FromData(item)).ToList()));

    public static MeteringPointRow ToRow(MeteringPoint aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            ResourceId = state.ResourceId,
            ParentId = state.ParentId is null ? null : state.ParentId.Value,
            Purpose = (int)state.Purpose,
            BranchIds = state.BranchIds.Select(item => item).ToList(),
            Source = ToTimeline(state.Source, value => (int)value),
            Name = state.Name,
            UnitId = state.UnitId,
            Fields = state.Fields?.ToDictionary(x => x.Key, x => ToData(x.Value)) ?? [],
        };
    }
    public static MeteringPoint FromRow(MeteringPointRow row) => MeteringPoint.Restore(new(row.Id, row.Version, row.Archived,
        row.ResourceId,
        row.ParentId is null ? null : row.ParentId.Value,
        Rules.EnumValue((PointPurpose)row.Purpose),
        row.BranchIds.Select(item => item).ToList(),
        FromTimeline(row.Source, value => Rules.EnumValue((PrimarySource)value)), row.Name, row.UnitId,
        row.Fields.ToDictionary(x => x.Key, x => FromData(x.Value))));

    public static PeriodObservationRow ToRow(PeriodObservation aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            OwnerId = state.OwnerId,
            UnitId = state.UnitId,
            Kind = (int)state.Kind,
            AcceptedFrom = aggregate.Active?.Period.From,
            AcceptedTo = aggregate.Active?.Period.To,
            AcceptedZone = aggregate.Active is { } active ? active.Zone ?? "total" : null,
            Revisions = state.Revisions.Select(item => ToData(item)).ToList(),
        };
    }
    public static PeriodObservation FromRow(PeriodObservationRow row) => PeriodObservation.Restore(new(row.Id, row.Version, row.Archived,
        row.OwnerId,
        row.UnitId,
        Rules.EnumValue((PeriodObservationKind)row.Kind),
        row.Revisions.Select(item => FromData(item)).ToList()));

    public static AttendanceRow ToRow(Attendance attendance) => new()
    {
        Id = attendance.Id, Version = attendance.Version, Archived = attendance.Archived, BranchId = attendance.BranchId,
        EffectiveFrom = attendance.Current.Observation.Period.From, EffectiveTo = attendance.Current.Observation.Period.To,
        CreatedAt = attendance.Revisions[0].CreatedAt,
        Revisions = attendance.Revisions.Select(x => new AttendanceRevisionData(x.Observation.Id,
            x.Observation.Period.From, x.Observation.Period.To, checked((int)x.Observation.Visitors), x.Observation.Source,
            x.Observation.Estimated, x.Author, x.CreatedAt, x.Reason,
            x.ExternalIds.Select(e => new AttendanceExternalIdData(e.Source, e.Value)).ToList())).ToList()
    };

    public static Attendance FromRow(AttendanceRow row) => Attendance.Restore(row.Id, row.Version, row.Archived,
        row.Revisions.Select(x => new AttendanceRevision(new OccupancyObservation(x.Id, row.BranchId,
            new Period(x.From, x.To), x.Visitors, x.Source, x.Estimated), x.Author, x.CreatedAt, x.Reason,
            x.ExternalIds.Select(e => new AttendanceExternalId(e.Source, e.Value)).ToArray())));

    public static BranchRow ToRow(Branch aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            Code = state.Code,
            Name = state.Name,
            Address = ToData(state.Address),
            TypeId = state.TypeId,
            Floors = state.Floors,
            ResponsibleUserIds = state.ResponsibleUserIds.Select(item => item).ToList(),
            PhotoFileIds = state.PhotoFileIds.Select(item => item).ToList(),
            DocumentFileIds = state.DocumentFileIds.Select(item => item).ToList(),
            Parameters = ToTimeline(state.Parameters, value => ToData(value)),
            OperationFrom = state.OperationFrom,
            OperationTo = state.OperationTo,
            SchemaId = state.SchemaId,
            Fields = state.Fields?.ToDictionary(x => x.Key, x => ToData(x.Value)) ?? [],
        };
    }
    public static Branch FromRow(BranchRow row) => Branch.Restore(new(row.Id, row.Version, row.Archived,
        row.Code,
        row.Name,
        FromData(row.Address),
        row.TypeId,
        row.Floors,
        row.ResponsibleUserIds.Select(item => item).ToList(),
        row.PhotoFileIds.Select(item => item).ToList(),
        row.DocumentFileIds.Select(item => item).ToList(),
        FromTimeline(row.Parameters, value => FromData(value)), row.OperationFrom, row.OperationTo, row.SchemaId,
        row.Fields.ToDictionary(x => x.Key, x => FromData(x.Value))));

    public static SpaceRow ToRow(Space aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            BranchId = state.BranchId,
            Name = state.Name,
            Floor = state.Floor,
            SchemaId = state.SchemaId,
            Fields = state.Fields?.ToDictionary(x => x.Key, x => ToData(x.Value)) ?? [],
            Area = ToTimeline(state.Area, value => value),
        };
    }
    public static Space FromRow(SpaceRow row) => Space.Restore(new(row.Id, row.Version, row.Archived,
        row.BranchId,
        row.Name,
        row.Floor,
        FromTimeline(row.Area, value => value), row.SchemaId, row.Fields.ToDictionary(x => x.Key, x => FromData(x.Value))));

    public static EquipmentRow ToRow(Equipment aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            BranchId = state.BranchId,
            SpaceId = state.SpaceId is null ? null : state.SpaceId.Value,
            TypeId = state.TypeId,
            Name = state.Name,
            SchemaId = state.SchemaId,
            Fields = state.Fields?.ToDictionary(x => x.Key, x => ToData(x.Value)) ?? [],
            FileIds = state.FileIds?.ToList() ?? [],
            SerialNumber = state.SerialNumber is null ? null : state.SerialNumber,
            InstalledOn = state.InstalledOn is null ? null : state.InstalledOn.Value,
        };
    }
    public static Equipment FromRow(EquipmentRow row) => Equipment.Restore(new(row.Id, row.Version, row.Archived,
        row.BranchId,
        row.SpaceId is null ? null : row.SpaceId.Value,
        row.TypeId,
        row.Name,
        row.SerialNumber is null ? null : row.SerialNumber,
        row.InstalledOn, row.SchemaId, row.Fields.ToDictionary(x => x.Key, x => FromData(x.Value)), row.FileIds));

    public static FloorPlanRow ToRow(FloorPlan aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            BranchId = state.BranchId,
            FileId = state.FileId,
            Markers = state.Markers.Select(item => ToData(item)).ToList(),
        };
    }
    public static FloorPlan FromRow(FloorPlanRow row) => FloorPlan.Restore(new(row.Id, row.Version, row.Archived,
        row.BranchId,
        row.FileId,
        row.Markers.Select(item => FromData(item)).ToList()));

    public static RegionRow ToRow(Region aggregate)
    {
        var state = aggregate.CaptureState();
        return new()
        {
            Id = state.Id, Version = state.Version, Archived = state.Archived,
            Code = state.Code,
            Name = state.Name,
        };
    }
    public static Region FromRow(RegionRow row) => Region.Restore(new(row.Id, row.Version, row.Archived,
        row.Code,
        row.Name));

}
