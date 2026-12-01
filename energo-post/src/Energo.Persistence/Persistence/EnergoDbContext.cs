using Microsoft.EntityFrameworkCore.Metadata;
using Energo.Persistence.Models;
using Energo.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Energo.Persistence;
public sealed class EnergoDbContext(DbContextOptions<EnergoDbContext> options) : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasPostgresExtension("btree_gist");
        BusinessModel.Configure(builder);
        builder.HasSequence<long>("directory_sequence", "access");
        CalculationResultModel.Configure(builder);
        const string directorySequence = "nextval('access.directory_sequence')";
        builder.Entity<AppUser>().Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence);
        builder.Entity<AppUser>().Property(x => x.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder.Entity<RoleAssignmentRow>().Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence)
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
        builder.Entity<RegionRow>().Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence)
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
        builder.Entity<RegionRow>().Property(x => x.RecordedAt).HasDefaultValueSql("CURRENT_TIMESTAMP")
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
        builder.Entity<RegionRow>().HasIndex(x => x.DirectorySequence);
        builder.Entity<CatalogDefinitionRow>(b =>
        {
            b.ToTable("catalog", "customization", t => t.HasCheckConstraint("ck_catalog_version", "\"Version\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.Property(x => x.Code).HasMaxLength(80);
            b.Property(x => x.Name).HasMaxLength(500);
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence)
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.Property(x => x.RecordedAt).HasDefaultValueSql("CURRENT_TIMESTAMP")
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.HasIndex(x => x.Code).IsUnique();
            b.HasIndex(x => x.DirectorySequence);
        });
        builder.Entity<UnitDefinitionRow>(b =>
        {
            b.ToTable("unit", "customization", t =>
            {
                t.HasCheckConstraint("ck_unit_version", "\"Version\" > 0");
                t.HasCheckConstraint("ck_unit_factor", "\"ToBaseFactor\" > 0");
            });
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.Property(x => x.Code).HasMaxLength(500);
            b.Property(x => x.Name).HasMaxLength(500);
            b.Property(x => x.ToBaseFactor).HasPrecision(27, 12);
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence)
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.Property(x => x.RecordedAt).HasDefaultValueSql("CURRENT_TIMESTAMP")
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.HasIndex(x => x.Code).IsUnique();
            b.HasIndex(x => x.DirectorySequence);
        });
        builder.Entity<ResourceDefinitionRow>().Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence)
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
        builder.Entity<ResourceDefinitionRow>().Property(x => x.RecordedAt).HasDefaultValueSql("CURRENT_TIMESTAMP")
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
        builder.Entity<ResourceDefinitionRow>().HasIndex(x => x.DirectorySequence);
        builder.Entity<CatalogItemRow>(b =>
        {
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence)
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.Property(x => x.RecordedAt).HasDefaultValueSql("CURRENT_TIMESTAMP")
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            JsonStorage.Configure(b.Property(x => x.Fields).HasDefaultValueSql("'{}'::jsonb"));
            b.HasIndex(x => x.DirectorySequence);
            b.HasOne<CatalogDefinitionRow>().WithMany().HasForeignKey(x => x.CatalogId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<EntitySchemaRow>().WithMany().HasForeignKey(x => x.SchemaId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<BranchRow>(b =>
        {
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence)
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.Property(x => x.RecordedAt).HasDefaultValueSql("CURRENT_TIMESTAMP")
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            JsonStorage.Configure(b.Property(x => x.Fields).HasDefaultValueSql("'{}'::jsonb"));
            b.HasIndex(x => x.DirectorySequence);
            b.HasOne<EntitySchemaRow>().WithMany().HasForeignKey(x => x.SchemaId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<BranchHistoryRow>(b =>
        {
            b.ToTable("branch_history", "registry", t =>
            {
                t.HasCheckConstraint("ck_branch_history_period", "\"EffectiveTo\" IS NULL OR \"EffectiveFrom\" < \"EffectiveTo\"");
                t.HasCheckConstraint("ck_branch_history_version", "\"Version\" > 0");
            });
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence);
            b.Property(x => x.Reason).HasMaxLength(500);
            JsonStorage.Configure(b.Property(x => x.Parameters));
            b.HasIndex(x => new { x.BranchId, x.DirectorySequence });
            b.HasOne<BranchRow>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<SpaceRow>(b =>
        {
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence)
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.Property(x => x.RecordedAt).HasDefaultValueSql("CURRENT_TIMESTAMP")
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            JsonStorage.Configure(b.Property(x => x.Fields).HasDefaultValueSql("'{}'::jsonb"));
            b.HasIndex(x => x.DirectorySequence);
            b.HasOne<EntitySchemaRow>().WithMany().HasForeignKey(x => x.SchemaId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<SpaceHistoryRow>(b =>
        {
            b.ToTable("space_history", "registry", t =>
            {
                t.HasCheckConstraint("ck_space_history_period", "\"EffectiveTo\" IS NULL OR \"EffectiveFrom\" < \"EffectiveTo\"");
                t.HasCheckConstraint("ck_space_history_version", "\"Version\" > 0");
                t.HasCheckConstraint("ck_space_history_area", "\"Area\" > 0");
            });
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence);
            b.Property(x => x.Area).HasPrecision(27, 12);
            b.Property(x => x.Reason).HasMaxLength(500);
            b.HasIndex(x => new { x.SpaceId, x.DirectorySequence });
            b.HasOne<SpaceRow>().WithMany().HasForeignKey(x => x.SpaceId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<AllocationRuleRow>(b =>
        {
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence)
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.Property(x => x.RecordedAt).HasDefaultValueSql("CURRENT_TIMESTAMP")
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.Property(x => x.Reason).HasMaxLength(500);
            b.HasIndex(x => x.DirectorySequence);
            b.HasOne<AllocationRuleRow>().WithMany().HasForeignKey(x => x.SupersedesId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<TariffAssignmentRow>(b =>
        {
            b.ToTable("tariff_assignment", "calculation", t => t.HasCheckConstraint("ck_tariff_assignment_version", "\"Version\" > 0"));
            b.Property(x => x.Version).IsConcurrencyToken();
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence)
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.Property(x => x.RecordedAt).HasDefaultValueSql("CURRENT_TIMESTAMP")
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.Property(x => x.Reason).HasMaxLength(500);
            b.HasIndex(x => x.DirectorySequence);
            b.HasOne<TariffAssignmentRow>().WithMany().HasForeignKey(x => x.SupersedesId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<TariffRow>(b =>
        {
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence)
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.Property(x => x.RecordedAt).HasDefaultValueSql("CURRENT_TIMESTAMP")
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.HasIndex(x => x.DirectorySequence);
        });
        builder.Entity<PeriodVolumeRevisionRow>(b =>
        {
            b.ToTable("period_volume_revision", "metering",
                t => t.HasCheckConstraint("ck_period_volume_revision_number", "\"Number\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence);
            b.HasIndex(x => x.DirectorySequence);
            b.HasIndex(x => new { x.ObservationId, x.Number }).IsUnique();
            b.HasOne<PeriodObservationRow>().WithMany().HasForeignKey(x => x.ObservationId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ReadingRevisionRow>(b =>
        {
            b.ToTable("reading_revision", "metering", t => t.HasCheckConstraint("ck_reading_revision_number", "\"Number\" > 0"));
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence);
            b.HasIndex(x => x.DirectorySequence);
            b.HasIndex(x => new { x.ReadingId, x.Number }).IsUnique();
            b.HasOne<ReadingRow>().WithMany().HasForeignKey(x => x.ReadingId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<MeterRow>(b =>
        {
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence)
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.Property(x => x.RecordedAt).HasDefaultValueSql("CURRENT_TIMESTAMP")
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.HasIndex(x => x.DirectorySequence);
        });
        builder.Entity<MeterVerificationRow>(b =>
        {
            b.ToTable("meter_verification", "metering", t =>
            {
                t.HasCheckConstraint("ck_meter_verification_dates", "\"VerifiedOn\" <= \"ValidUntil\"");
                t.HasCheckConstraint("ck_meter_verification_result", "\"Result\" IN (0, 1)");
                t.HasCheckConstraint("ck_meter_verification_version", "\"Version\" > 0");
            });
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence);
            b.Property(x => x.Reason).HasMaxLength(500);
            b.HasIndex(x => new { x.MeterId, x.DirectorySequence });
            b.HasOne<MeterRow>().WithMany().HasForeignKey(x => x.MeterId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<InstallationRow>(b =>
        {
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence)
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.Property(x => x.RecordedAt).HasDefaultValueSql("CURRENT_TIMESTAMP")
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.HasIndex(x => x.DirectorySequence);
        });
        builder.Entity<MeteringPointRow>(b =>
        {
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence)
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.Property(x => x.RecordedAt).HasDefaultValueSql("CURRENT_TIMESTAMP")
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.HasIndex(x => x.DirectorySequence);
            b.HasOne<UnitDefinitionRow>().WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<SourceRuleRow>(b =>
        {
            b.ToTable("source_rule", "metering", t =>
            {
                t.HasCheckConstraint("ck_source_rule_period", "\"EffectiveTo\" IS NULL OR \"EffectiveFrom\" < \"EffectiveTo\"");
                t.HasCheckConstraint("ck_source_rule_version", "\"Version\" > 0");
                t.HasCheckConstraint("ck_source_rule_source", "\"Source\" IN (0, 1)");
            });
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence);
            b.Property(x => x.Reason).HasMaxLength(500);
            b.HasIndex(x => new { x.PointId, x.DirectorySequence });
            b.HasOne<MeteringPointRow>().WithMany().HasForeignKey(x => x.PointId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EquipmentRow>(b =>
        {
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence)
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.Property(x => x.RecordedAt).HasDefaultValueSql("CURRENT_TIMESTAMP")
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            JsonStorage.Configure(b.Property(x => x.Fields).HasDefaultValueSql("'{}'::jsonb"));
            JsonStorage.Configure(b.Property(x => x.FileIds).HasDefaultValueSql("'[]'::jsonb"));
            b.HasIndex(x => x.DirectorySequence);
            b.HasOne<EntitySchemaRow>().WithMany().HasForeignKey(x => x.SchemaId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<NotificationRow>(b =>
        {
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.Property(x => x.RecordedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.HasIndex(x => new { x.RecipientId, x.DirectorySequence });
        });
        builder.Entity<WorkOrderRow>(b =>
        {
            JsonStorage.Configure(b.Property(x => x.ScheduleHistory).HasDefaultValueSql("'[]'::jsonb"));
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.Property(x => x.RecordedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            b.Property(x => x.Description).HasMaxLength(10000);
            JsonStorage.Configure(b.Property(x => x.Fields).HasDefaultValueSql("'{}'::jsonb"));
            b.HasIndex(x => x.DirectorySequence);
            b.HasIndex(x => new { x.BranchId, x.State, x.DueAt });
            b.ToTable("work_order", "maintenance", t => t.HasCheckConstraint("ck_work_order_schedule", "\"ScheduledAt\" <= \"DueAt\""));
            b.HasOne<EntitySchemaRow>().WithMany().HasForeignKey(x => x.SchemaId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<EquipmentRow>().WithMany().HasForeignKey(x => x.EquipmentId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<MaintenancePlanRow>().HasOne<EquipmentRow>().WithMany().HasForeignKey(x => x.EquipmentId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<AttendanceRow>(b =>
        {
            b.ToTable("occupancy", "registry", t =>
            {
                t.HasCheckConstraint("ck_occupancy_period", "\"EffectiveFrom\" < \"EffectiveTo\"");
                t.HasCheckConstraint("ck_occupancy_version", "\"Version\" > 0");
            });
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Version).IsConcurrencyToken();
            b.Property(x => x.DirectorySequence).HasDefaultValueSql(directorySequence)
                .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
            JsonStorage.Configure(b.Property(x => x.Revisions));
            b.HasIndex(x => new { x.BranchId, x.DirectorySequence });
            b.HasOne<BranchRow>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<AppUser>().HasIndex(x => x.DirectorySequence);
        builder.Entity<RoleAssignmentRow>().HasIndex(x => x.DirectorySequence);
        SessionModel.Configure(builder);
        foreach (var entity in builder.Model.GetEntityTypes())
            if (entity.GetTableName()?.StartsWith("AspNet", StringComparison.Ordinal) == true) entity.SetSchema("access");
        builder.Entity<AppUser>().Property(x => x.DisplayName).HasMaxLength(500);
        builder.Entity<AppUser>().Property(x => x.IsActive).HasDefaultValue(true);
        builder.Entity<AppUser>().Property(x => x.Version).HasDefaultValue(1L).IsConcurrencyToken();
        builder.Entity<AppUser>().HasIndex(x => x.NormalizedEmail).IsUnique();
        builder.Entity<OutboxMessage>(b =>
        {
            b.ToTable("outbox_messages", "exchange");
            b.HasKey(x => x.Id);
            b.Property(x => x.Type).HasMaxLength(200).IsRequired();
            b.Property(x => x.Payload).HasColumnType("jsonb").IsRequired();
            b.HasIndex(x => new { x.ProcessedAt, x.OccurredAt });
            b.Property(x => x.LeaseOwner).HasMaxLength(200);
            b.Property(x => x.LastErrorCode).HasMaxLength(200);
            b.HasIndex(x => new { x.AvailableAt, x.OccurredAt, x.Id })
                .HasFilter("\"ProcessedAt\" IS NULL AND \"FailedAt\" IS NULL");
            b.ToTable(t => t.HasCheckConstraint("ck_outbox_attempts", "\"Attempts\" >= 0"));
        });
    }
}
