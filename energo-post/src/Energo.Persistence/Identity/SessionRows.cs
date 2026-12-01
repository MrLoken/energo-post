namespace Energo.Persistence.Identity;

public sealed class SessionFamilyRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string SecurityStamp { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class RefreshTokenRow
{
    public byte[] TokenHash { get; set; } = [];
    public byte[] CsrfHash { get; set; } = [];
    public Guid FamilyId { get; set; }
    public DateTimeOffset IssuedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
}

public sealed class LoginAttemptRow
{
    public long Id { get; set; }
    public byte[] AccountHash { get; set; } = [];
    public byte[] AddressHash { get; set; } = [];
    public DateTimeOffset AttemptedAt { get; set; }
}
