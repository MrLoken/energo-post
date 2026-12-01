using Energo.Persistence.Identity;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
namespace Energo.Persistence;
internal static class StorageConstraints
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<RoleAssignmentRow>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<BranchRow>().HasOne<CatalogItemRow>().WithMany().HasForeignKey(x => x.TypeId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<SpaceRow>().HasOne<BranchRow>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<EquipmentRow>().HasOne<BranchRow>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<EquipmentRow>().HasOne<SpaceRow>().WithMany().HasForeignKey(x => x.SpaceId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<EquipmentRow>().HasOne<CatalogItemRow>().WithMany().HasForeignKey(x => x.TypeId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<InstallationRow>().HasOne<MeterRow>().WithMany().HasForeignKey(x => x.MeterId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<InstallationRow>().HasOne<MeteringPointRow>().WithMany().HasForeignKey(x => x.PointId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<MeteringPointRow>().HasOne<MeteringPointRow>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<MeteringPointRow>().HasOne<ResourceDefinitionRow>().WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<MeterRow>().HasOne<ResourceDefinitionRow>().WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<ReadingRow>().HasOne<InstallationRow>().WithMany().HasForeignKey(x => x.InstallationId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<AllocationRuleRow>().HasOne<MeteringPointRow>().WithMany().HasForeignKey(x => x.PointId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<CustomRecordRow>().HasOne<EntitySchemaRow>().WithMany().HasForeignKey(x => x.SchemaId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<WorkOrderRow>().HasOne<BranchRow>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<WorkOrderRow>().HasOne<MaintenancePlanRow>().WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<WorkOrderRow>().HasOne<ContractorRow>().WithMany().HasForeignKey(x => x.ContractorId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<MaintenancePlanRow>().HasOne<BranchRow>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<WorkflowInstanceRow>().HasOne<CustomRecordRow>().WithMany().HasForeignKey(x => x.RecordId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<WorkflowInstanceRow>().HasOne<WorkflowDefinitionRow>().WithMany().HasForeignKey(x => x.DefinitionId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<RecommendationRow>().HasOne<BranchRow>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<RecommendationRow>().HasOne<CalculationSnapshotRow>().WithMany().HasForeignKey(x => x.CalculationSnapshotId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<SavingInitiativeRow>().HasOne<RecommendationRow>().WithMany().HasForeignKey(x => x.RecommendationId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<AnomalyRow>().HasOne<BranchRow>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<AnomalyRow>().HasOne<CalculationSnapshotRow>().WithMany().HasForeignKey(x => x.SnapshotId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<BudgetRow>().HasOne<BranchRow>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<BudgetRow>().HasOne<ResourceDefinitionRow>().WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<StoredFileRow>().HasOne<BranchRow>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<FloorPlanRow>().HasOne<BranchRow>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<FloorPlanRow>().HasOne<StoredFileRow>().WithMany().HasForeignKey(x => x.FileId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<ImportBatchRow>().HasOne<StoredFileRow>().WithMany().HasForeignKey(x => x.FileId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<RecognitionDraftRow>().HasOne<StoredFileRow>().WithMany().HasForeignKey(x => x.FileId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<InstalledRegisterRow>().HasOne<InstallationRow>().WithMany().HasForeignKey(x => x.InstallationId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<TariffAssignmentRow>().HasOne<MeteringPointRow>().WithMany().HasForeignKey(x => x.PointId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<TariffAssignmentRow>().HasOne<TariffRow>().WithMany().HasForeignKey(x => x.TariffId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<TariffAssignmentRow>().HasOne<ResourceDefinitionRow>().WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<BranchRow>().HasIndex(x => x.Code).IsUnique();
        model.Entity<RegionRow>().HasIndex(x => x.Code).IsUnique();
        model.Entity<ResourceDefinitionRow>().HasIndex(x => x.Code).IsUnique();
        model.Entity<CatalogItemRow>().HasIndex(x => new { x.CatalogId, x.Code }).IsUnique();
        model.Entity<EntitySchemaRow>().HasIndex(x => new { x.TypeId, x.SchemaVersion }).IsUnique();
        model.Entity<WorkflowInstanceRow>().HasIndex(x => x.RecordId).IsUnique();
        model.Entity<WorkOrderRow>().HasIndex(x => new { x.PlanId, x.OccurrenceKey }).IsUnique().HasFilter("\"PlanId\" IS NOT NULL");
        model.Entity<ReadingRow>().HasIndex(x => new { x.RegisterId, x.AcceptedAt }).IsUnique().HasFilter("\"AcceptedAt\" IS NOT NULL");
        model.Entity<ReadingRow>().Property(x => x.AcceptedValue).HasPrecision(28, 12);
        model.Entity<InstalledRegisterRow>(b => { b.ToTable("installed_register", "metering"); b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever(); b.HasAlternateKey(x => new { x.Id, x.InstallationId }); });
        model.Entity<ReadingRow>().HasOne<InstalledRegisterRow>().WithMany().HasForeignKey(x => new { x.RegisterId, x.InstallationId }).HasPrincipalKey(x => new { x.Id, x.InstallationId }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<TariffAssignmentRow>(b => { b.ToTable("tariff_assignment", "calculation"); b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever(); b.Property(x => x.Zone).HasMaxLength(500); });
        model.Entity<ExternalIdentifierRow>(b => { b.ToTable("external_identifier", "exchange"); b.HasKey(x => new { x.Source, x.EntityType, x.ExternalValue }); b.Property(x => x.Source).HasMaxLength(100); b.Property(x => x.EntityType).HasMaxLength(100); b.Property(x => x.ExternalValue).HasMaxLength(200); b.HasIndex(x => new { x.EntityType, x.EntityId }); });
        model.Entity<InboxEntryRow>(b => { b.ToTable("inbox_entry", "exchange"); b.HasKey(x => new { x.Consumer, x.EventId }); b.Property(x => x.Consumer).HasMaxLength(200); });
        model.Entity<IdempotencyRow>(b => { b.ToTable("idempotency", "exchange"); b.HasKey(x => new { x.SubjectId, x.OperationId, x.Path, x.Key }); b.Property(x => x.OperationId).HasMaxLength(200); b.Property(x => x.Path).HasMaxLength(500); b.Property(x => x.Key).HasMaxLength(200); b.Property(x => x.RequestHash).HasMaxLength(64); b.Property(x => x.ResponseJson).HasColumnType("jsonb"); b.HasIndex(x => x.ExpiresAt); });
        model.Entity<AuditEntryRow>(b => { b.ToTable("audit_entry", "exchange"); b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever(); b.Property(x => x.EntityType).HasMaxLength(100); b.Property(x => x.Action).HasMaxLength(100); b.Property(x => x.Reason).HasMaxLength(2000); b.HasIndex(x => new { x.EntityType, x.EntityId, x.Version }); });
    }
}
