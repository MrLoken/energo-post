using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
namespace Energo.Persistence;

internal static class BusinessModel
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<RoleAssignmentRow>(b =>
        {
            b.ToTable("role_assignment", "access", t => t.HasCheckConstraint("ck_role_assignment_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.UserId);
            JsonStorage.Configure(b.Property(x => x.Scope));
        });
        model.Entity<AnomalyRow>(b =>
        {
            b.ToTable("anomaly", "analytics", t =>
            {
                t.HasCheckConstraint("ck_anomaly_version", "\"Version\" > 0");
                t.HasCheckConstraint("ck_anomaly_evidence", """
                    ("SnapshotId" IS NOT NULL AND "RunId" IS NULL AND "RuleId" IS NULL AND "ResourceId" IS NULL
                        AND "From" IS NULL AND "To" IS NULL AND "InputVersion" IS NULL AND "Severity" IS NULL AND "Metric" IS NULL)
                    OR ("SnapshotId" IS NULL AND "RunId" IS NOT NULL AND "RuleId" IS NOT NULL AND "ResourceId" IS NOT NULL
                        AND "From" IS NOT NULL AND "To" IS NOT NULL AND "To" > "From"
                        AND "InputVersion" IS NOT NULL AND "Severity" IS NOT NULL AND "Metric" IS NOT NULL)
                    """);
            });
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.BranchId);
            b.HasIndex(x => x.SnapshotId);
            b.Property(x => x.DirectorySequence).HasDefaultValueSql("nextval('access.directory_sequence')")
                .Metadata.SetAfterSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Ignore);
            b.Property(x => x.InputVersion).HasMaxLength(64);
            b.HasIndex(x => x.DirectorySequence);
            b.HasIndex(x => new { x.RuleId, x.BranchId, x.ResourceId, x.From, x.To, x.InputVersion }).IsUnique()
                .HasFilter("\"RuleId\" IS NOT NULL");
            b.HasOne<CalculationRunRow>().WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<AnomalyRuleRow>().WithMany().HasForeignKey(x => x.RuleId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ResourceDefinitionRow>().WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.RuleCode).HasColumnType("text");
            JsonStorage.Configure(b.Property(x => x.Evaluation));
            JsonStorage.Configure(b.Property(x => x.Metric));
        });
        model.Entity<AnomalyRuleRow>(b =>
        {
            b.ToTable("anomaly_rule", "analytics", t => t.HasCheckConstraint("ck_anomaly_rule_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.Property(x => x.DirectorySequence).HasDefaultValueSql("nextval('access.directory_sequence')")
                .Metadata.SetAfterSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Ignore);
            b.Property(x => x.Name).HasMaxLength(500);
            b.Property(x => x.Threshold).HasPrecision(27, 12);
            b.HasIndex(x => x.DirectorySequence);
            b.HasOne<ResourceDefinitionRow>().WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Restrict);
            JsonStorage.Configure(b.Property(x => x.Scope));
        });
        model.Entity<BudgetRow>(b =>
        {
            b.ToTable("budget", "analytics", t => t.HasCheckConstraint("ck_budget_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.BranchId);
            b.HasIndex(x => x.ResourceId);
            JsonStorage.Configure(b.Property(x => x.Period));
            b.Property(x => x.AmountRubles).HasPrecision(28, 12);
        });
        model.Entity<RecommendationRow>(b =>
        {
            b.ToTable("recommendation", "analytics", t => t.HasCheckConstraint("ck_recommendation_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.BranchId);
            b.HasIndex(x => x.CalculationSnapshotId);
            b.Property(x => x.Explanation).HasColumnType("text");
            JsonStorage.Configure(b.Property(x => x.Estimate));
            JsonStorage.Configure(b.Property(x => x.EvidenceIds));
            b.Property(x => x.ExclusionGroup).HasColumnType("text");
        });
        model.Entity<SavingInitiativeRow>(b =>
        {
            b.ToTable("saving_initiative", "analytics", t => t.HasCheckConstraint("ck_saving_initiative_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.RecommendationId);
            JsonStorage.Configure(b.Property(x => x.Expected));
            b.Property(x => x.ActualInvestment).HasPrecision(28, 12);
            JsonStorage.Configure(b.Property(x => x.Assessment));
        });
        model.Entity<ScriptDefinitionRow>(b =>
        {
            b.ToTable("script_definition", "automation", t => t.HasCheckConstraint("ck_script_definition_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.Property(x => x.Code).HasColumnType("text");
            b.Property(x => x.Hash).HasColumnType("text");
            b.Property(x => x.LanguageVersion).HasColumnType("text");
            b.Property(x => x.HostApiVersion).HasColumnType("text");
            JsonStorage.Configure(b.Property(x => x.EntryPoints));
            JsonStorage.Configure(b.Property(x => x.QueryIds));
        });
        model.Entity<WorkflowDefinitionRow>(b =>
        {
            b.ToTable("workflow_definition", "automation", t => t.HasCheckConstraint("ck_workflow_definition_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.TypeId);
            JsonStorage.Configure(b.Property(x => x.States));
            JsonStorage.Configure(b.Property(x => x.Transitions));
        });
        model.Entity<WorkflowInstanceRow>(b =>
        {
            b.ToTable("workflow_instance", "automation", t => t.HasCheckConstraint("ck_workflow_instance_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.RecordId);
            b.HasIndex(x => x.TypeId);
            b.HasIndex(x => x.DefinitionId);
            b.Property(x => x.State).HasColumnType("text");
            b.HasIndex(x => x.LastActorId);
        });
        model.Entity<CalculationSnapshotRow>(b =>
        {
            b.ToTable("calculation_snapshot", "calculation", t => t.HasCheckConstraint("ck_calculation_snapshot_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            JsonStorage.Configure(b.Property(x => x.Provenance));
            JsonStorage.Configure(b.Property(x => x.Consumption));
            JsonStorage.Configure(b.Property(x => x.Costs));
        });
        model.Entity<AllocationRuleRow>(b =>
        {
            b.ToTable("allocation_rule", "calculation", t => t.HasCheckConstraint("ck_allocation_rule_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.PointId);
            JsonStorage.Configure(b.Property(x => x.Period));
            JsonStorage.Configure(b.Property(x => x.Recipients));
        });
        model.Entity<TariffRow>(b =>
        {
            b.ToTable("tariff", "calculation", t => t.HasCheckConstraint("ck_tariff_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.Property(x => x.Name).HasColumnType("text");
            JsonStorage.Configure(b.Property(x => x.Rates));
        });
        model.Entity<CatalogItemRow>(b =>
        {
            b.ToTable("catalog_item", "customization", t => t.HasCheckConstraint("ck_catalog_item_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.CatalogId);
            b.Property(x => x.Code).HasColumnType("text");
            b.Property(x => x.DisplayName).HasColumnType("text");
        });
        model.Entity<ResourceDefinitionRow>(b =>
        {
            b.ToTable("resource_definition", "customization", t => t.HasCheckConstraint("ck_resource_definition_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.Property(x => x.Code).HasColumnType("text");
            b.Property(x => x.DisplayName).HasColumnType("text");
            JsonStorage.Configure(b.Property(x => x.BaseUnit));
        });
        model.Entity<EntitySchemaRow>(b =>
        {
            b.ToTable("entity_schema", "customization", t => t.HasCheckConstraint("ck_entity_schema_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.TypeId);
            b.Property(x => x.DisplayName).HasColumnType("text");
            JsonStorage.Configure(b.Property(x => x.Fields));
        });
        model.Entity<CustomRecordRow>(b =>
        {
            b.ToTable("custom_record", "customization", t => t.HasCheckConstraint("ck_custom_record_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.TypeId);
            b.HasIndex(x => x.SchemaId);
            JsonStorage.Configure(b.Property(x => x.Scope));
            JsonStorage.Configure(b.Property(x => x.Values));
            JsonStorage.Configure(b.Property(x => x.MigrationHistory));
        });
        model.Entity<StoredFileRow>(b =>
        {
            b.ToTable("stored_file", "exchange", t => t.HasCheckConstraint("ck_stored_file_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.OwnerId);
            b.HasIndex(x => x.BranchId);
            b.Property(x => x.Name).HasColumnType("text");
            b.Property(x => x.MediaType).HasColumnType("text");
            b.Property(x => x.RejectionReason).HasColumnType("text");
        });
        model.Entity<BackgroundJobRow>(b =>
        {
            b.ToTable("background_job", "exchange", t => t.HasCheckConstraint("ck_background_job_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.SubjectId);
            b.HasIndex(x => x.ResultId);
            b.Property(x => x.ErrorCode).HasColumnType("text");
        });
        model.Entity<ImportBatchRow>(b =>
        {
            b.ToTable("import_batch", "exchange", t => t.HasCheckConstraint("ck_import_batch_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.FileId);
            b.HasIndex(x => x.PreviewId);
            JsonStorage.Configure(b.Property(x => x.Rows));
            JsonStorage.Configure(b.Property(x => x.CommittedRows));
        });
        model.Entity<RecognitionDraftRow>(b =>
        {
            b.ToTable("recognition_draft", "exchange", t => t.HasCheckConstraint("ck_recognition_draft_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.FileId);
            JsonStorage.Configure(b.Property(x => x.Fields));
            JsonStorage.Configure(b.Property(x => x.ConfirmedValues));
        });
        model.Entity<MaintenancePlanRow>(b =>
        {
            b.ToTable("maintenance_plan", "maintenance", t => t.HasCheckConstraint("ck_maintenance_plan_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.BranchId);
            JsonStorage.Configure(b.Property(x => x.Schedule));
        });
        model.Entity<ContractorRow>(b =>
        {
            b.ToTable("contractor", "maintenance", t => t.HasCheckConstraint("ck_contractor_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.Property(x => x.Name).HasColumnType("text");
            b.Property(x => x.Contact).HasColumnType("text");
        });
        model.Entity<NotificationRow>(b =>
        {
            b.ToTable("notification", "maintenance", t => t.HasCheckConstraint("ck_notification_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.RecipientId);
            b.HasIndex(x => x.RelatedEntityId);
            b.Property(x => x.Message).HasColumnType("text");
        });
        model.Entity<WorkOrderRow>(b =>
        {
            b.ToTable("work_order", "maintenance", t => t.HasCheckConstraint("ck_work_order_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.BranchId);
            b.HasIndex(x => x.WorkTypeId);
            b.HasIndex(x => x.PlanId);
            b.Property(x => x.OccurrenceKey).HasColumnType("text");
            b.Property(x => x.Title).HasColumnType("text");
            b.HasIndex(x => x.AssigneeId);
            b.HasIndex(x => x.ContractorId);
            b.Property(x => x.PlannedCost).HasPrecision(28, 12);
            b.Property(x => x.ActualCost).HasPrecision(28, 12);
            JsonStorage.Configure(b.Property(x => x.Attachments));
            JsonStorage.Configure(b.Property(x => x.Checklist));
        });
        model.Entity<MeterRow>(b =>
        {
            b.ToTable("meter", "metering", t => t.HasCheckConstraint("ck_meter_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.Property(x => x.SerialNumber).HasColumnType("text");
            b.HasIndex(x => x.ResourceId);
            JsonStorage.Configure(b.Property(x => x.Registers));
            JsonStorage.Configure(b.Property(x => x.Verifications));
            JsonStorage.Configure(b.Property(x => x.FileIds));
            b.Property(x => x.Model).HasMaxLength(500);
            b.Property(x => x.Manufacturer).HasMaxLength(500);
        });
        model.Entity<InstallationRow>(b =>
        {
            b.ToTable("installation", "metering", t => t.HasCheckConstraint("ck_installation_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.MeterId);
            b.HasIndex(x => x.PointId);
            JsonStorage.Configure(b.Property(x => x.Period));
            JsonStorage.Configure(b.Property(x => x.Coefficient));
            JsonStorage.Configure(b.Property(x => x.InitialValues));
            JsonStorage.Configure(b.Property(x => x.FinalValues));
            JsonStorage.Configure(b.Property(x => x.RegisterEvents));
            JsonStorage.Configure(b.Property(x => x.Registers));
        });
        model.Entity<ReadingRow>(b =>
        {
            b.ToTable("reading", "metering", t => t.HasCheckConstraint("ck_reading_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.InstallationId);
            b.HasIndex(x => x.RegisterId);
            JsonStorage.Configure(b.Property(x => x.InstallationPeriod));
            JsonStorage.Configure(b.Property(x => x.Revisions));
        });
        model.Entity<MeteringPointRow>(b =>
        {
            b.ToTable("metering_point", "metering", t => t.HasCheckConstraint("ck_metering_point_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.ResourceId);
            b.HasIndex(x => x.ParentId);
            JsonStorage.Configure(b.Property(x => x.BranchIds));
            b.Property(x => x.Name).HasMaxLength(500);
            JsonStorage.Configure(b.Property(x => x.Fields));
            JsonStorage.Configure(b.Property(x => x.Source));
        });
        model.Entity<PeriodObservationRow>(b =>
        {
            b.ToTable("period_observation", "metering", t => t.HasCheckConstraint("ck_period_observation_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.OwnerId);
            b.HasIndex(x => x.UnitId);
            JsonStorage.Configure(b.Property(x => x.Revisions));
        });
        model.Entity<BranchRow>(b =>
        {
            b.ToTable("branch", "registry", t => t.HasCheckConstraint("ck_branch_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.Property(x => x.Code).HasColumnType("text");
            b.Property(x => x.Name).HasColumnType("text");
            JsonStorage.Configure(b.Property(x => x.Address));
            b.HasIndex(x => x.TypeId);
            JsonStorage.Configure(b.Property(x => x.ResponsibleUserIds));
            JsonStorage.Configure(b.Property(x => x.PhotoFileIds));
            JsonStorage.Configure(b.Property(x => x.DocumentFileIds));
            JsonStorage.Configure(b.Property(x => x.Parameters));
        });
        model.Entity<SpaceRow>(b =>
        {
            b.ToTable("space", "registry", t => t.HasCheckConstraint("ck_space_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.BranchId);
            b.Property(x => x.Name).HasColumnType("text");
            JsonStorage.Configure(b.Property(x => x.Area));
        });
        model.Entity<EquipmentRow>(b =>
        {
            b.ToTable("equipment", "registry", t => t.HasCheckConstraint("ck_equipment_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.BranchId);
            b.HasIndex(x => x.SpaceId);
            b.HasIndex(x => x.TypeId);
            b.Property(x => x.Name).HasColumnType("text");
            b.Property(x => x.SerialNumber).HasColumnType("text");
        });
        model.Entity<FloorPlanRow>(b =>
        {
            b.ToTable("floor_plan", "registry", t => t.HasCheckConstraint("ck_floor_plan_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.BranchId);
            b.HasIndex(x => x.FileId);
            JsonStorage.Configure(b.Property(x => x.Markers));
        });
        model.Entity<RegionRow>(b =>
        {
            b.ToTable("region", "registry", t => t.HasCheckConstraint("ck_region_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.Property(x => x.Code).HasColumnType("text");
            b.Property(x => x.Name).HasColumnType("text");
        });
        StorageConstraints.Configure(model);
    }
}
