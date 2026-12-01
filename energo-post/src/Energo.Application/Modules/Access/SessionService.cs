using System.Security.Cryptography;
using System.Text;
using Energo.Application.Abstractions;

namespace Energo.Application.Modules.Access;

public enum SessionOutcome { Succeeded, InvalidCredentials, Expired, InvalidCsrf, RateLimited }
public sealed record IssuedSession(Guid FamilyId, SessionUser User, string RefreshToken, string CsrfToken,
    DateTimeOffset AccessExpiresAt, DateTimeOffset RefreshExpiresAt);
public sealed record SessionResult(SessionOutcome Outcome, IssuedSession? Session = null, DateTimeOffset? RetryAt = null);

public sealed class SessionService(ISessionStore store, IClock clock)
{
    private static readonly TimeSpan AccessLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(7);

    public async Task<SessionResult> LoginAsync(string email, string password, string address, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var retry = await store.ReserveLoginAttemptAsync(
            Hash("account:" + email.Normalize().ToUpperInvariant()), Hash("address:" + address), now, cancellationToken);
        if (retry.HasValue) return new(SessionOutcome.RateLimited, RetryAt: retry);

        var user = await store.VerifyPasswordAsync(email, password, cancellationToken);
        if (user is null) return new(SessionOutcome.InvalidCredentials);

        now = clock.UtcNow;
        var session = Create(Guid.NewGuid(), user, now);
        return await store.StartAsync(session.FamilyId, user, Secret(session), now, cancellationToken)
            ? new(SessionOutcome.Succeeded, session) : new(SessionOutcome.InvalidCredentials);
    }

    public async Task<SessionResult> RefreshAsync(string token, string csrf, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var refresh = NewToken();
        var nextCsrf = NewToken();
        var expiresAt = now + RefreshLifetime;
        var replacement = new SessionSecret(Hash(refresh), Hash(nextCsrf), expiresAt);
        var change = await store.ChangeAsync(Hash(token), Hash(csrf), replacement, now, cancellationToken);

        return change.Status == SessionChangeStatus.Accepted
            ? new(SessionOutcome.Succeeded,
                new IssuedSession(change.FamilyId, change.User!, refresh, nextCsrf, AccessExpiry(now), expiresAt))
            : new(ToOutcome(change.Status));
    }

    public async Task<SessionOutcome> LogoutAsync(string token, string csrf, CancellationToken cancellationToken)
    {
        var change = await store.ChangeAsync(Hash(token), Hash(csrf), null, clock.UtcNow, cancellationToken);
        return ToOutcome(change.Status);
    }

    public Task<bool> IsCurrentAsync(Guid familyId, Guid userId, CancellationToken cancellationToken) =>
        store.IsCurrentAsync(familyId, userId, clock.UtcNow, cancellationToken);

    private static IssuedSession Create(Guid familyId, SessionUser user, DateTimeOffset now) =>
        new(familyId, user, NewToken(), NewToken(), AccessExpiry(now), now + RefreshLifetime);

    private static SessionSecret Secret(IssuedSession session) =>
        new(Hash(session.RefreshToken), Hash(session.CsrfToken), session.RefreshExpiresAt);

    private static DateTimeOffset AccessExpiry(DateTimeOffset now) =>
        DateTimeOffset.FromUnixTimeSeconds((now + AccessLifetime).ToUnixTimeSeconds());

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
    private static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    private static SessionOutcome ToOutcome(SessionChangeStatus status) => status switch
    {
        SessionChangeStatus.Accepted => SessionOutcome.Succeeded,
        SessionChangeStatus.InvalidCsrf => SessionOutcome.InvalidCsrf,
        _ => SessionOutcome.Expired
    };
}
