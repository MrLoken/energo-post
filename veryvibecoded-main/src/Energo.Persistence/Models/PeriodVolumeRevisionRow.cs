namespace Energo.Persistence.Models;

public sealed class PeriodVolumeRevisionRow
{
    public Guid Id { get; set; }
    public Guid ObservationId { get; set; }
    public int Number { get; set; }
    public long DirectorySequence { get; set; }
}
