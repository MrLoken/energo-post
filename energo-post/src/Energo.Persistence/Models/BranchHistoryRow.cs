namespace Energo.Persistence.Models;

public sealed class BranchHistoryRow : StorageRow
{
    public Guid BranchId { get; set; }
    public Guid RegionId { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public BranchParametersData Parameters { get; set; } = default!;
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long DirectorySequence { get; set; }
}
