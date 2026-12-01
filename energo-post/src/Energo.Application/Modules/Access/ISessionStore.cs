namespace Energo.Application.Modules.Access;

public sealed record SessionUser(Guid Id, string Version, string DisplayName, string Email, string SecurityStamp);
public sealed record SessionSecret(byte[] TokenHash, byte[] CsrfHash, DateTimeOffset ExpiresAt);
public sealed record SessionChange(SessionChangeStatus Status, Guid FamilyId = default, SessionUser? User = null);
public enum SessionChangeStatus { Accepted, Expired, InvalidCsrf }

public interface ISessionStore
{
    Task<DateTimeOffset?> ReserveLoginAttemptAsync(byte[] accountHash, byte[] addressHash,
        DateTimeOffset now, CancellationToken cancellationToken);
    Task<SessionUser?> VerifyPasswordAsync(string email, string password, CancellationToken cancellationToken);
    Task<bool> StartAsync(Guid familyId, SessionUser user, SessionSecret secret,
        DateTimeOffset now, CancellationToken cancellationToken);
    Task<SessionChange> ChangeAsync(byte[] tokenHash, byte[] csrfHash, SessionSecret? replacement,
        DateTimeOffset now, CancellationToken cancellationToken);
    Task<bool> IsCurrentAsync(Guid familyId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken);
}
