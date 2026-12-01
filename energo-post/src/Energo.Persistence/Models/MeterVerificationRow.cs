namespace Energo.Persistence.Models;

public sealed class MeterVerificationRow : StorageRow
{
    public Guid MeterId { get; set; }
    public long DirectorySequence { get; set; }
    public DateOnly VerifiedOn { get; set; }
    public DateOnly ValidUntil { get; set; }
    public int Result { get; set; }
    public Guid CertificateFileId { get; set; }
    public string Reason { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
