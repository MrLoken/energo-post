namespace Energo.Persistence.Models;

public sealed class SpaceHistoryRow : StorageRow
{
    public Guid SpaceId { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public decimal Area { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long DirectorySequence { get; set; }
}
