namespace Energo.Persistence.Models;

public sealed record AttendanceExternalIdData(string Source, string Value);
public sealed record AttendanceRevisionData(Guid Id, DateTimeOffset From, DateTimeOffset To, int Visitors, string Source,
    bool Estimated, Guid Author, DateTimeOffset CreatedAt, string? Reason, List<AttendanceExternalIdData> ExternalIds);

public sealed class AttendanceRow : StorageRow
{
    public Guid BranchId { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset EffectiveTo { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public long DirectorySequence { get; set; }
    public List<AttendanceRevisionData> Revisions { get; set; } = [];
}
