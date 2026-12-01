using Energo.Persistence.Models;

namespace Energo.Persistence.Identity;

public sealed class IntegrationTokenRow
{
    public Guid Id { get; set; }
    public Guid SubjectId { get; set; }
    public Guid IssuerId { get; set; }
    public string Name { get; set; } = string.Empty;
    public byte[] TokenHash { get; set; } = [];
    public string[] Permissions { get; set; } = [];
    public AccessScopeData Scope { get; set; } = default!;
    public DateTimeOffset IssuedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}
