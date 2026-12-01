namespace Energo.Persistence.Models;

public sealed class InstalledRegisterRow
{
    public Guid Id { get; set; }
    public Guid InstallationId { get; set; }
}
public sealed class TariffAssignmentRow : StorageRow
{
    public long DirectorySequence { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public string Reason { get; set; } = "";
    public Guid? SupersedesId { get; set; }
    public Guid PointId { get; set; }
    public Guid TariffId { get; set; }
    public Guid ResourceId { get; set; }
    public string Zone { get; set; } = "";
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
}
public sealed class ExternalIdentifierRow
{
    public string Source { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string ExternalValue { get; set; } = "";
    public Guid EntityId { get; set; }
}
public sealed class InboxEntryRow
{
    public string Consumer { get; set; } = "";
    public Guid EventId { get; set; }
    public DateTimeOffset ProcessedAt { get; set; }
}
public sealed class IdempotencyRow
{
    public Guid SubjectId { get; set; }
    public string OperationId { get; set; } = "";
    public string Path { get; set; } = "";
    public string Key { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public int StatusCode { get; set; }
    public string ResponseJson { get; set; } = "{}";
    public DateTimeOffset ExpiresAt { get; set; }
}
public sealed class AuditEntryRow
{
    public Guid Id { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public string EntityType { get; set; } = "";
    public Guid EntityId { get; set; }
    public long Version { get; set; }
    public string Action { get; set; } = "";
    public string Reason { get; set; } = "";
}
