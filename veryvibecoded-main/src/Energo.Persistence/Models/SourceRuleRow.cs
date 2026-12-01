namespace Energo.Persistence.Models;

public sealed class SourceRuleRow : StorageRow
{
    public Guid PointId { get; set; }
    public long DirectorySequence { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public int Source { get; set; }
    public string Reason { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
