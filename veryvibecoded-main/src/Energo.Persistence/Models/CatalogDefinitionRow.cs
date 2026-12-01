namespace Energo.Persistence.Models;

public sealed class CatalogDefinitionRow : StorageRow
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Kind { get; set; }
    public long DirectorySequence { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
