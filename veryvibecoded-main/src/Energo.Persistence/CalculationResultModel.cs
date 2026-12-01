using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;

namespace Energo.Persistence;

internal static class CalculationResultModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<CalculationRunRow>(builder =>
        {
            builder.ToTable("calculation_run", "calculation", table =>
                table.HasCheckConstraint("ck_calculation_run_period", "\"From\" < \"To\""));
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Id).ValueGeneratedNever();
            builder.Property(x => x.DirectorySequence).HasDefaultValueSql("nextval('access.directory_sequence')");
            builder.Property(x => x.InputVersion).HasMaxLength(64);
            builder.Property(x => x.AnalysisJson).HasColumnType("jsonb");
            JsonStorage.Configure(builder.Property(x => x.Inputs));
            JsonStorage.Configure(builder.Property(x => x.Coverage));
            builder.HasIndex(x => x.DirectorySequence);
            builder.HasIndex(x => x.PublicationSequence).IsUnique();
            builder.HasIndex(x => x.InputVersion);
            builder.HasIndex(x => x.TargetPointId);
            builder.HasOne<BackgroundJobRow>().WithOne().HasForeignKey<CalculationRunRow>(x => x.Id).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<ConsumptionLineRow>(builder =>
        {
            builder.ToTable("consumption_line", "calculation", table =>
            {
                table.HasCheckConstraint("ck_consumption_line_period", "\"From\" < \"To\"");
                table.HasCheckConstraint("ck_consumption_line_volume", "\"Volume\" >= 0");
                table.HasCheckConstraint("ck_consumption_line_estimated_share", "\"EstimatedShare\" BETWEEN 0 AND 1");
                table.HasCheckConstraint("ck_consumption_line_cost", "(\"Net\" IS NULL) = (\"Vat\" IS NULL)");
            });
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Id).ValueGeneratedNever();
            builder.Property(x => x.Zone).HasMaxLength(500);
            builder.Property(x => x.Volume).HasPrecision(27, 12);
            builder.Property(x => x.Net).HasPrecision(17, 2);
            builder.Property(x => x.Vat).HasPrecision(17, 2);
            builder.Property(x => x.EstimatedShare).HasPrecision(13, 12);
            builder.HasIndex(x => new { x.BranchId, x.From });
            builder.HasIndex(x => new { x.PointId, x.From });
            builder.HasOne<CalculationRunRow>().WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
