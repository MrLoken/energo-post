using System.Buffers.Binary;
using System.Security.Cryptography;
using Energo.Application.Modules.Access;
using Energo.Domain.Modules.Access;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Identity;
using Energo.Persistence.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Energo.Infrastructure.Identity;

internal sealed class PostgresSessionStore(EnergoDbContext db, UserManager<AppUser> users) : ISessionStore, ICurrentAccessReader
{
    private static readonly TimeSpan LoginWindow = TimeSpan.FromMinutes(15);

    public async Task<DateTimeOffset?> ReserveLoginAttemptAsync(byte[] accountHash, byte[] addressHash,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var keys = new[] { BinaryPrimitives.ReadInt64BigEndian(accountHash), BinaryPrimitives.ReadInt64BigEndian(addressHash) };
        foreach (var key in keys.Distinct().Order())
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken);

        var cutoff = now - LoginWindow;
        var attempts = db.Set<LoginAttemptRow>().Where(x => x.AttemptedAt > cutoff);
        var account = await WindowEndAsync(attempts.Where(x => x.AccountHash == accountHash), cancellationToken);
        var address = await WindowEndAsync(attempts.Where(x => x.AddressHash == addressHash), cancellationToken);
        if (account.HasValue || address.HasValue)
            return account is null || address > account ? address : account;

        db.Set<LoginAttemptRow>().Add(new() { AccountHash = accountHash, AddressHash = addressHash, AttemptedAt = now });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    private static async Task<DateTimeOffset?> WindowEndAsync(IQueryable<LoginAttemptRow> attempts, CancellationToken cancellationToken)
    {
        var threshold = await attempts.OrderByDescending(x => x.AttemptedAt).Skip(9)
            .Select(x => (DateTimeOffset?)x.AttemptedAt).FirstOrDefaultAsync(cancellationToken);
        return threshold + LoginWindow;
    }

    public async Task<SessionUser?> VerifyPasswordAsync(string email, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await users.FindByEmailAsync(email);
        return user is not null && CanLogin(user) && await users.CheckPasswordAsync(user, password)
            ? Map(user) : null;
    }

    public async Task<bool> StartAsync(Guid familyId, SessionUser user, SessionSecret secret,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!await db.Users.AnyAsync(x => x.Id == user.Id && x.IsActive && !x.IsService && x.SecurityStamp == user.SecurityStamp, cancellationToken))
            return false;

        db.Set<SessionFamilyRow>().Add(new()
        {
            Id = familyId, UserId = user.Id, SecurityStamp = user.SecurityStamp,
            CreatedAt = now, ExpiresAt = secret.ExpiresAt
        });
        db.Set<RefreshTokenRow>().Add(RefreshToken(familyId, secret, now));
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<SessionChange> ChangeAsync(byte[] tokenHash, byte[] csrfHash, SessionSecret? replacement,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        var familyId = await db.Set<RefreshTokenRow>().Where(x => x.TokenHash == tokenHash)
            .Select(x => (Guid?)x.FamilyId).SingleOrDefaultAsync(cancellationToken);
        if (familyId is not { } id) return new(SessionChangeStatus.Expired);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var families = await db.Set<SessionFamilyRow>()
            .FromSqlInterpolated($"SELECT * FROM access.session_family WHERE \"Id\" = {id} FOR UPDATE")
            .ToListAsync(cancellationToken);
        var family = families.SingleOrDefault();
        if (family is null || family.RevokedAt.HasValue || family.ExpiresAt <= now)
            return new(SessionChangeStatus.Expired);

        var token = await db.Set<RefreshTokenRow>().SingleAsync(x => x.TokenHash == tokenHash, cancellationToken);
        if (!CryptographicOperations.FixedTimeEquals(token.CsrfHash, csrfHash))
            return new(SessionChangeStatus.InvalidCsrf);

        var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == family.UserId, cancellationToken);
        if (token.UsedAt.HasValue || !CanLogin(user) || user.SecurityStamp != family.SecurityStamp)
        {
            family.RevokedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(SessionChangeStatus.Expired);
        }
        if (token.ExpiresAt <= now) return new(SessionChangeStatus.Expired);

        token.UsedAt = now;
        if (replacement is null)
        {
            family.RevokedAt = now;
            await db.SaveChangesAsync(cancellationToken);
        }
        else
        {
            family.ExpiresAt = replacement.ExpiresAt;
            await db.SaveChangesAsync(cancellationToken);
            db.Set<RefreshTokenRow>().Add(RefreshToken(id, replacement, now));
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return new(SessionChangeStatus.Accepted, id, Map(user));
    }

    public Task<bool> IsCurrentAsync(Guid familyId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        (from family in db.Set<SessionFamilyRow>()
         join user in db.Users on family.UserId equals user.Id
         where family.Id == familyId && user.Id == userId && user.IsActive && !user.IsService
             && family.RevokedAt == null && family.ExpiresAt > now && family.SecurityStamp == user.SecurityStamp
         select family.Id).AnyAsync(cancellationToken);

    public async Task<SessionUser?> FindUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == userId, cancellationToken);
        return user is not null && CanLogin(user) ? Map(user) : null;
    }

    public async Task<IReadOnlyList<RoleAssignment>> ListAssignmentsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var rows = await db.Set<RoleAssignmentRow>().AsNoTracking()
            .Where(x => x.UserId == userId && !x.Archived).OrderBy(x => x.Id).ToListAsync(cancellationToken);
        return rows.Select(StorageMapper.FromRow).ToArray();
    }

    private static bool CanLogin(AppUser user) =>
        user.IsActive && !user.IsService && !string.IsNullOrWhiteSpace(user.SecurityStamp)
        && !string.IsNullOrWhiteSpace(user.Email) && !string.IsNullOrWhiteSpace(user.DisplayName)
        && !string.IsNullOrWhiteSpace(user.ConcurrencyStamp);

    private static SessionUser Map(AppUser user) =>
        new(user.Id, user.Version.ToString(System.Globalization.CultureInfo.InvariantCulture), user.DisplayName, user.Email!, user.SecurityStamp!);

    private static RefreshTokenRow RefreshToken(Guid familyId, SessionSecret secret, DateTimeOffset now) =>
        new() { TokenHash = secret.TokenHash, CsrfHash = secret.CsrfHash, FamilyId = familyId, IssuedAt = now, ExpiresAt = secret.ExpiresAt };
}
