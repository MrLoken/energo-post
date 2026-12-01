using Energo.Application.Abstractions;
using Energo.Infrastructure.Mapping;
using Energo.Persistence.Models;
using Microsoft.Extensions.DependencyInjection;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Analytics;
using Energo.Domain.Modules.Automation;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Exchange;
using Energo.Domain.Modules.Maintenance;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;
namespace Energo.Infrastructure.Repositories;
internal static class RepositoryRegistration
{
    internal static void AddAggregateRepositories(this IServiceCollection services)
    {
        services.AddSingleton<IRowMapper<RoleAssignment, RoleAssignmentRow>, RoleAssignmentMapper>();
        services.AddScoped<IAggregateRepository<RoleAssignment>, AggregateRepository<RoleAssignment, RoleAssignmentRow>>();
        services.AddSingleton<IRowMapper<Anomaly, AnomalyRow>, AnomalyMapper>();
        services.AddScoped<IAggregateRepository<Anomaly>, AggregateRepository<Anomaly, AnomalyRow>>();
        services.AddSingleton<IRowMapper<AnomalyRule, AnomalyRuleRow>, AnomalyRuleMapper>();
        services.AddScoped<IAggregateRepository<AnomalyRule>, AggregateRepository<AnomalyRule, AnomalyRuleRow>>();
        services.AddSingleton<IRowMapper<Budget, BudgetRow>, BudgetMapper>();
        services.AddScoped<IAggregateRepository<Budget>, AggregateRepository<Budget, BudgetRow>>();
        services.AddSingleton<IRowMapper<Recommendation, RecommendationRow>, RecommendationMapper>();
        services.AddScoped<IAggregateRepository<Recommendation>, AggregateRepository<Recommendation, RecommendationRow>>();
        services.AddSingleton<IRowMapper<SavingInitiative, SavingInitiativeRow>, SavingInitiativeMapper>();
        services.AddScoped<IAggregateRepository<SavingInitiative>, AggregateRepository<SavingInitiative, SavingInitiativeRow>>();
        services.AddSingleton<IRowMapper<ScriptDefinition, ScriptDefinitionRow>, ScriptDefinitionMapper>();
        services.AddScoped<IAggregateRepository<ScriptDefinition>, AggregateRepository<ScriptDefinition, ScriptDefinitionRow>>();
        services.AddSingleton<IRowMapper<WorkflowDefinition, WorkflowDefinitionRow>, WorkflowDefinitionMapper>();
        services.AddScoped<IAggregateRepository<WorkflowDefinition>, AggregateRepository<WorkflowDefinition, WorkflowDefinitionRow>>();
        services.AddSingleton<IRowMapper<WorkflowInstance, WorkflowInstanceRow>, WorkflowInstanceMapper>();
        services.AddScoped<IAggregateRepository<WorkflowInstance>, AggregateRepository<WorkflowInstance, WorkflowInstanceRow>>();
        services.AddSingleton<IRowMapper<CalculationSnapshot, CalculationSnapshotRow>, CalculationSnapshotMapper>();
        services.AddScoped<IAggregateRepository<CalculationSnapshot>, AggregateRepository<CalculationSnapshot, CalculationSnapshotRow>>();
        services.AddSingleton<IRowMapper<AllocationRule, AllocationRuleRow>, AllocationRuleMapper>();
        services.AddScoped<IAggregateRepository<AllocationRule>, AggregateRepository<AllocationRule, AllocationRuleRow>>();
        services.AddSingleton<IRowMapper<TariffAssignmentRevision, TariffAssignmentRow>, TariffAssignmentMapper>();
        services.AddScoped<IAggregateRepository<TariffAssignmentRevision>, AggregateRepository<TariffAssignmentRevision, TariffAssignmentRow>>();
        services.AddSingleton<IRowMapper<Tariff, TariffRow>, TariffMapper>();
        services.AddScoped<IAggregateRepository<Tariff>, AggregateRepository<Tariff, TariffRow>>();
        services.AddSingleton<IRowMapper<UnitDefinition, UnitDefinitionRow>, UnitDefinitionMapper>();
        services.AddScoped<IAggregateRepository<UnitDefinition>, AggregateRepository<UnitDefinition, UnitDefinitionRow>>();
        services.AddSingleton<IRowMapper<CatalogDefinition, CatalogDefinitionRow>, CatalogDefinitionMapper>();
        services.AddScoped<IAggregateRepository<CatalogDefinition>, AggregateRepository<CatalogDefinition, CatalogDefinitionRow>>();
        services.AddSingleton<IRowMapper<CatalogItem, CatalogItemRow>, CatalogItemMapper>();
        services.AddScoped<IAggregateRepository<CatalogItem>, AggregateRepository<CatalogItem, CatalogItemRow>>();
        services.AddSingleton<IRowMapper<ResourceDefinition, ResourceDefinitionRow>, ResourceDefinitionMapper>();
        services.AddScoped<IAggregateRepository<ResourceDefinition>, AggregateRepository<ResourceDefinition, ResourceDefinitionRow>>();
        services.AddSingleton<IRowMapper<EntitySchema, EntitySchemaRow>, EntitySchemaMapper>();
        services.AddScoped<IAggregateRepository<EntitySchema>, AggregateRepository<EntitySchema, EntitySchemaRow>>();
        services.AddSingleton<IRowMapper<CustomRecord, CustomRecordRow>, CustomRecordMapper>();
        services.AddScoped<IAggregateRepository<CustomRecord>, AggregateRepository<CustomRecord, CustomRecordRow>>();
        services.AddSingleton<IRowMapper<StoredFile, StoredFileRow>, StoredFileMapper>();
        services.AddScoped<IAggregateRepository<StoredFile>, AggregateRepository<StoredFile, StoredFileRow>>();
        services.AddSingleton<IRowMapper<BackgroundJob, BackgroundJobRow>, BackgroundJobMapper>();
        services.AddScoped<IAggregateRepository<BackgroundJob>, AggregateRepository<BackgroundJob, BackgroundJobRow>>();
        services.AddSingleton<IRowMapper<ImportBatch, ImportBatchRow>, ImportBatchMapper>();
        services.AddScoped<IAggregateRepository<ImportBatch>, AggregateRepository<ImportBatch, ImportBatchRow>>();
        services.AddSingleton<IRowMapper<RecognitionDraft, RecognitionDraftRow>, RecognitionDraftMapper>();
        services.AddScoped<IAggregateRepository<RecognitionDraft>, AggregateRepository<RecognitionDraft, RecognitionDraftRow>>();
        services.AddSingleton<IRowMapper<MaintenancePlan, MaintenancePlanRow>, MaintenancePlanMapper>();
        services.AddScoped<IAggregateRepository<MaintenancePlan>, AggregateRepository<MaintenancePlan, MaintenancePlanRow>>();
        services.AddSingleton<IRowMapper<Contractor, ContractorRow>, ContractorMapper>();
        services.AddScoped<IAggregateRepository<Contractor>, AggregateRepository<Contractor, ContractorRow>>();
        services.AddSingleton<IRowMapper<Notification, NotificationRow>, NotificationMapper>();
        services.AddScoped<IAggregateRepository<Notification>, AggregateRepository<Notification, NotificationRow>>();
        services.AddSingleton<IRowMapper<WorkOrder, WorkOrderRow>, WorkOrderMapper>();
        services.AddScoped<IAggregateRepository<WorkOrder>, AggregateRepository<WorkOrder, WorkOrderRow>>();
        services.AddSingleton<IRowMapper<Meter, MeterRow>, MeterMapper>();
        services.AddScoped<IAggregateRepository<Meter>, AggregateRepository<Meter, MeterRow>>();
        services.AddSingleton<IRowMapper<Installation, InstallationRow>, InstallationMapper>();
        services.AddScoped<IAggregateRepository<Installation>, AggregateRepository<Installation, InstallationRow>>();
        services.AddSingleton<IRowMapper<Reading, ReadingRow>, ReadingMapper>();
        services.AddScoped<IAggregateRepository<Reading>, AggregateRepository<Reading, ReadingRow>>();
        services.AddSingleton<IRowMapper<MeteringPoint, MeteringPointRow>, MeteringPointMapper>();
        services.AddScoped<IAggregateRepository<MeteringPoint>, AggregateRepository<MeteringPoint, MeteringPointRow>>();
        services.AddSingleton<IRowMapper<PeriodObservation, PeriodObservationRow>, PeriodObservationMapper>();
        services.AddScoped<IAggregateRepository<PeriodObservation>, AggregateRepository<PeriodObservation, PeriodObservationRow>>();
        services.AddSingleton<IRowMapper<Attendance, AttendanceRow>, AttendanceMapper>();
        services.AddScoped<IAggregateRepository<Attendance>, AggregateRepository<Attendance, AttendanceRow>>();
        services.AddSingleton<IRowMapper<Branch, BranchRow>, BranchMapper>();
        services.AddScoped<IAggregateRepository<Branch>, AggregateRepository<Branch, BranchRow>>();
        services.AddSingleton<IRowMapper<Space, SpaceRow>, SpaceMapper>();
        services.AddScoped<IAggregateRepository<Space>, AggregateRepository<Space, SpaceRow>>();
        services.AddSingleton<IRowMapper<Equipment, EquipmentRow>, EquipmentMapper>();
        services.AddScoped<IAggregateRepository<Equipment>, AggregateRepository<Equipment, EquipmentRow>>();
        services.AddSingleton<IRowMapper<FloorPlan, FloorPlanRow>, FloorPlanMapper>();
        services.AddScoped<IAggregateRepository<FloorPlan>, AggregateRepository<FloorPlan, FloorPlanRow>>();
        services.AddSingleton<IRowMapper<Region, RegionRow>, RegionMapper>();
        services.AddScoped<IAggregateRepository<Region>, AggregateRepository<Region, RegionRow>>();
    }
    private sealed class UnitDefinitionMapper : IRowMapper<UnitDefinition, UnitDefinitionRow>
    {
        public UnitDefinitionRow ToRow(UnitDefinition aggregate) => new()
        {
            Id = aggregate.Id, Version = aggregate.Version, Archived = aggregate.Archived, Code = aggregate.Code,
            Name = aggregate.Name, Dimension = (int)aggregate.Conversion.Dimension, ToBaseFactor = aggregate.Conversion.ToBaseFactor
        };
        public UnitDefinition FromRow(UnitDefinitionRow row) =>
            UnitDefinition.Restore(row.Id, row.Version, row.Archived, row.Code, row.Name, (Dimension)row.Dimension, row.ToBaseFactor);
    }

    private sealed class CatalogDefinitionMapper : IRowMapper<CatalogDefinition, CatalogDefinitionRow>
    {
        public CatalogDefinitionRow ToRow(CatalogDefinition aggregate) => new()
        {
            Id = aggregate.Id, Version = aggregate.Version, Archived = aggregate.Archived,
            Code = aggregate.Code, Name = aggregate.Name, Kind = (int)aggregate.Kind
        };
        public CatalogDefinition FromRow(CatalogDefinitionRow row) =>
            CatalogDefinition.Restore(row.Id, row.Version, row.Archived, row.Code, row.Name, (CatalogKind)row.Kind);
    }

    private sealed class AttendanceMapper : IRowMapper<Attendance, AttendanceRow>
    {
        public AttendanceRow ToRow(Attendance a) => StorageMapper.ToRow(a);
        public Attendance FromRow(AttendanceRow row) => StorageMapper.FromRow(row);
    }

    private sealed class RoleAssignmentMapper : IRowMapper<RoleAssignment, RoleAssignmentRow>
    {
        public RoleAssignmentRow ToRow(RoleAssignment aggregate) => StorageMapper.ToRow(aggregate);
        public RoleAssignment FromRow(RoleAssignmentRow row) => StorageMapper.FromRow(row);
    }
    private sealed class AnomalyMapper : IRowMapper<Anomaly, AnomalyRow>
    {
        public AnomalyRow ToRow(Anomaly aggregate) => StorageMapper.ToRow(aggregate);
        public Anomaly FromRow(AnomalyRow row) => StorageMapper.FromRow(row);
    }
    private sealed class AnomalyRuleMapper : IRowMapper<AnomalyRule, AnomalyRuleRow>
    {
        public AnomalyRuleRow ToRow(AnomalyRule aggregate) => StorageMapper.ToRow(aggregate);
        public AnomalyRule FromRow(AnomalyRuleRow row) => StorageMapper.FromRow(row);
    }
    private sealed class BudgetMapper : IRowMapper<Budget, BudgetRow>
    {
        public BudgetRow ToRow(Budget aggregate) => StorageMapper.ToRow(aggregate);
        public Budget FromRow(BudgetRow row) => StorageMapper.FromRow(row);
    }
    private sealed class RecommendationMapper : IRowMapper<Recommendation, RecommendationRow>
    {
        public RecommendationRow ToRow(Recommendation aggregate) => StorageMapper.ToRow(aggregate);
        public Recommendation FromRow(RecommendationRow row) => StorageMapper.FromRow(row);
    }
    private sealed class SavingInitiativeMapper : IRowMapper<SavingInitiative, SavingInitiativeRow>
    {
        public SavingInitiativeRow ToRow(SavingInitiative aggregate) => StorageMapper.ToRow(aggregate);
        public SavingInitiative FromRow(SavingInitiativeRow row) => StorageMapper.FromRow(row);
    }
    private sealed class ScriptDefinitionMapper : IRowMapper<ScriptDefinition, ScriptDefinitionRow>
    {
        public ScriptDefinitionRow ToRow(ScriptDefinition aggregate) => StorageMapper.ToRow(aggregate);
        public ScriptDefinition FromRow(ScriptDefinitionRow row) => StorageMapper.FromRow(row);
    }
    private sealed class WorkflowDefinitionMapper : IRowMapper<WorkflowDefinition, WorkflowDefinitionRow>
    {
        public WorkflowDefinitionRow ToRow(WorkflowDefinition aggregate) => StorageMapper.ToRow(aggregate);
        public WorkflowDefinition FromRow(WorkflowDefinitionRow row) => StorageMapper.FromRow(row);
    }
    private sealed class WorkflowInstanceMapper : IRowMapper<WorkflowInstance, WorkflowInstanceRow>
    {
        public WorkflowInstanceRow ToRow(WorkflowInstance aggregate) => StorageMapper.ToRow(aggregate);
        public WorkflowInstance FromRow(WorkflowInstanceRow row) => StorageMapper.FromRow(row);
    }
    private sealed class CalculationSnapshotMapper : IRowMapper<CalculationSnapshot, CalculationSnapshotRow>
    {
        public CalculationSnapshotRow ToRow(CalculationSnapshot aggregate) => StorageMapper.ToRow(aggregate);
        public CalculationSnapshot FromRow(CalculationSnapshotRow row) => StorageMapper.FromRow(row);
    }
    private sealed class AllocationRuleMapper : IRowMapper<AllocationRule, AllocationRuleRow>
    {
        public AllocationRuleRow ToRow(AllocationRule aggregate) => StorageMapper.ToRow(aggregate);
        public AllocationRule FromRow(AllocationRuleRow row) => StorageMapper.FromRow(row);
    }
    private sealed class TariffAssignmentMapper : IRowMapper<TariffAssignmentRevision, TariffAssignmentRow>
    {
        public TariffAssignmentRow ToRow(TariffAssignmentRevision aggregate) => StorageMapper.ToRow(aggregate);
        public TariffAssignmentRevision FromRow(TariffAssignmentRow row) => StorageMapper.FromRow(row);
    }

    private sealed class TariffMapper : IRowMapper<Tariff, TariffRow>
    {
        public TariffRow ToRow(Tariff aggregate) => StorageMapper.ToRow(aggregate);
        public Tariff FromRow(TariffRow row) => StorageMapper.FromRow(row);
    }
    private sealed class CatalogItemMapper : IRowMapper<CatalogItem, CatalogItemRow>
    {
        public CatalogItemRow ToRow(CatalogItem aggregate) => StorageMapper.ToRow(aggregate);
        public CatalogItem FromRow(CatalogItemRow row) => StorageMapper.FromRow(row);
    }
    private sealed class ResourceDefinitionMapper : IRowMapper<ResourceDefinition, ResourceDefinitionRow>
    {
        public ResourceDefinitionRow ToRow(ResourceDefinition aggregate) => StorageMapper.ToRow(aggregate);
        public ResourceDefinition FromRow(ResourceDefinitionRow row) => StorageMapper.FromRow(row);
    }
    private sealed class EntitySchemaMapper : IRowMapper<EntitySchema, EntitySchemaRow>
    {
        public EntitySchemaRow ToRow(EntitySchema aggregate) => StorageMapper.ToRow(aggregate);
        public EntitySchema FromRow(EntitySchemaRow row) => StorageMapper.FromRow(row);
    }
    private sealed class CustomRecordMapper : IRowMapper<CustomRecord, CustomRecordRow>
    {
        public CustomRecordRow ToRow(CustomRecord aggregate) => StorageMapper.ToRow(aggregate);
        public CustomRecord FromRow(CustomRecordRow row) => StorageMapper.FromRow(row);
    }
    private sealed class StoredFileMapper : IRowMapper<StoredFile, StoredFileRow>
    {
        public StoredFileRow ToRow(StoredFile aggregate) => StorageMapper.ToRow(aggregate);
        public StoredFile FromRow(StoredFileRow row) => StorageMapper.FromRow(row);
    }
    private sealed class BackgroundJobMapper : IRowMapper<BackgroundJob, BackgroundJobRow>
    {
        public BackgroundJobRow ToRow(BackgroundJob aggregate) => StorageMapper.ToRow(aggregate);
        public BackgroundJob FromRow(BackgroundJobRow row) => StorageMapper.FromRow(row);
    }
    private sealed class ImportBatchMapper : IRowMapper<ImportBatch, ImportBatchRow>
    {
        public ImportBatchRow ToRow(ImportBatch aggregate) => StorageMapper.ToRow(aggregate);
        public ImportBatch FromRow(ImportBatchRow row) => StorageMapper.FromRow(row);
    }
    private sealed class RecognitionDraftMapper : IRowMapper<RecognitionDraft, RecognitionDraftRow>
    {
        public RecognitionDraftRow ToRow(RecognitionDraft aggregate) => StorageMapper.ToRow(aggregate);
        public RecognitionDraft FromRow(RecognitionDraftRow row) => StorageMapper.FromRow(row);
    }
    private sealed class MaintenancePlanMapper : IRowMapper<MaintenancePlan, MaintenancePlanRow>
    {
        public MaintenancePlanRow ToRow(MaintenancePlan aggregate) => StorageMapper.ToRow(aggregate);
        public MaintenancePlan FromRow(MaintenancePlanRow row) => StorageMapper.FromRow(row);
    }
    private sealed class ContractorMapper : IRowMapper<Contractor, ContractorRow>
    {
        public ContractorRow ToRow(Contractor aggregate) => StorageMapper.ToRow(aggregate);
        public Contractor FromRow(ContractorRow row) => StorageMapper.FromRow(row);
    }
    private sealed class NotificationMapper : IRowMapper<Notification, NotificationRow>
    {
        public NotificationRow ToRow(Notification aggregate) => StorageMapper.ToRow(aggregate);
        public Notification FromRow(NotificationRow row) => StorageMapper.FromRow(row);
    }
    private sealed class WorkOrderMapper : IRowMapper<WorkOrder, WorkOrderRow>
    {
        public WorkOrderRow ToRow(WorkOrder aggregate) => StorageMapper.ToRow(aggregate);
        public WorkOrder FromRow(WorkOrderRow row) => StorageMapper.FromRow(row);
    }
    private sealed class MeterMapper : IRowMapper<Meter, MeterRow>
    {
        public MeterRow ToRow(Meter aggregate) => StorageMapper.ToRow(aggregate);
        public Meter FromRow(MeterRow row) => StorageMapper.FromRow(row);
    }
    private sealed class InstallationMapper : IRowMapper<Installation, InstallationRow>
    {
        public InstallationRow ToRow(Installation aggregate) => StorageMapper.ToRow(aggregate);
        public Installation FromRow(InstallationRow row) => StorageMapper.FromRow(row);
    }
    private sealed class ReadingMapper : IRowMapper<Reading, ReadingRow>
    {
        public ReadingRow ToRow(Reading aggregate) => StorageMapper.ToRow(aggregate);
        public Reading FromRow(ReadingRow row) => StorageMapper.FromRow(row);
    }
    private sealed class MeteringPointMapper : IRowMapper<MeteringPoint, MeteringPointRow>
    {
        public MeteringPointRow ToRow(MeteringPoint aggregate) => StorageMapper.ToRow(aggregate);
        public MeteringPoint FromRow(MeteringPointRow row) => StorageMapper.FromRow(row);
    }
    private sealed class PeriodObservationMapper : IRowMapper<PeriodObservation, PeriodObservationRow>
    {
        public PeriodObservationRow ToRow(PeriodObservation aggregate) => StorageMapper.ToRow(aggregate);
        public PeriodObservation FromRow(PeriodObservationRow row) => StorageMapper.FromRow(row);
    }
    private sealed class BranchMapper : IRowMapper<Branch, BranchRow>
    {
        public BranchRow ToRow(Branch aggregate) => StorageMapper.ToRow(aggregate);
        public Branch FromRow(BranchRow row) => StorageMapper.FromRow(row);
    }
    private sealed class SpaceMapper : IRowMapper<Space, SpaceRow>
    {
        public SpaceRow ToRow(Space aggregate) => StorageMapper.ToRow(aggregate);
        public Space FromRow(SpaceRow row) => StorageMapper.FromRow(row);
    }
    private sealed class EquipmentMapper : IRowMapper<Equipment, EquipmentRow>
    {
        public EquipmentRow ToRow(Equipment aggregate) => StorageMapper.ToRow(aggregate);
        public Equipment FromRow(EquipmentRow row) => StorageMapper.FromRow(row);
    }
    private sealed class FloorPlanMapper : IRowMapper<FloorPlan, FloorPlanRow>
    {
        public FloorPlanRow ToRow(FloorPlan aggregate) => StorageMapper.ToRow(aggregate);
        public FloorPlan FromRow(FloorPlanRow row) => StorageMapper.FromRow(row);
    }
    private sealed class RegionMapper : IRowMapper<Region, RegionRow>
    {
        public RegionRow ToRow(Region aggregate) => StorageMapper.ToRow(aggregate);
        public Region FromRow(RegionRow row) => StorageMapper.FromRow(row);
    }
}

