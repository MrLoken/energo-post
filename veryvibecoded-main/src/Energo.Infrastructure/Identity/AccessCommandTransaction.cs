using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Energo.Application.Modules.Access;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;

namespace Energo.Infrastructure.Identity;

internal sealed class AccessCommandTransaction(EnergoDbContext db)
{
    internal static Task LockAdministrationAsync(EnergoDbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(2849534839425332102)", cancellationToken);

    internal async Task<T> ExecuteAsync<T>(Guid actorId, string operation, Guid? target, AccessCommandKey key,
        DateTimeOffset now, int status, Func<Task> authorize, Func<Task<T>> command, CancellationToken cancellationToken, Func<T, string>? oneTimeReceipt = null, string? resourcePath = null)
    {
        var path = resourcePath ?? target?.ToString("D") ?? string.Empty;
        var keyText = key.IdempotencyKey.ToString("D");
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{actorId:D}/{operation}/{path}/{keyText}"));
        var lockId = BinaryPrimitives.ReadInt64BigEndian(hash);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var acquired = await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({lockId}) AS \"Value\"")
            .SingleAsync(cancellationToken);
        if (!acquired)
        {
            await authorize();
            throw new AccessCommandException("operationInProgress", "The command is already running.");
        }

        await LockAdministrationAsync(db, cancellationToken);
        await authorize();

        var entries = db.Set<IdempotencyRow>();
        var existing = await entries.FindAsync([actorId, operation, path, keyText], cancellationToken);
        if (existing is not null && existing.ExpiresAt > now)
        {
            if (existing.RequestHash != key.Fingerprint)
                throw new AccessCommandException("idempotencyConflict", "The key was used for a different request.");
            if (oneTimeReceipt is not null)
                throw new AccessCommandException("tokenAlreadyIssued", "The integration token was already issued.");
            return JsonSerializer.Deserialize<T>(existing.ResponseJson)!;
        }

        var result = await command();
        if (existing is null)
        {
            existing = new() { SubjectId = actorId, OperationId = operation, Path = path, Key = keyText };
            entries.Add(existing);
        }
        existing.RequestHash = key.Fingerprint;
        existing.StatusCode = status;
        existing.ResponseJson = oneTimeReceipt is null ? JsonSerializer.Serialize(result) : oneTimeReceipt(result);
        existing.ExpiresAt = now.AddDays(7);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
