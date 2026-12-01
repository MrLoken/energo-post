namespace Energo.Persistence.Models;

public sealed class UnitDefinitionRow : StorageRow
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Dimension { get; set; }
    public decimal ToBaseFactor { get; set; }
    public long DirectorySequence { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
