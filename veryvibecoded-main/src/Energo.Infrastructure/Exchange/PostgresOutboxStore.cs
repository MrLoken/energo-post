using Energo.Application.Modules.Exchange;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace Energo.Infrastructure.Exchange;

internal sealed class PostgresOutboxStore(EnergoDbContext db) : IOutboxStore
{
    public async Task<IReadOnlyList<OutboxLease>> ClaimAsync(string consumer, IReadOnlyCollection<string> supportedTypes, int limit, CancellationToken cancellationToken)
    {
        ValidateName(consumer); ArgumentNullException.ThrowIfNull(supportedTypes);
        if (limit is < 1 or > 200 || supportedTypes.Count is < 1 or > 200) throw new ArgumentOutOfRangeException(nameof(limit));
        foreach (var type in supportedTypes) ValidateName(type);
        // A crashed sixth attempt must become failed too, not remain permanently invisible.
        await db.Database.ExecuteSqlRawAsync("""
            WITH exhausted AS (
                SELECT "Id" FROM exchange.outbox_messages
                WHERE "ProcessedAt" IS NULL AND "FailedAt" IS NULL AND "Attempts" >= 6
                    AND ("LeaseUntil" IS NULL OR "LeaseUntil" <= clock_timestamp()) AND "Type" = ANY(@types)
                ORDER BY "OccurredAt", "Id" FOR UPDATE SKIP LOCKED LIMIT @limit
            )
            UPDATE exchange.outbox_messages m SET "FailedAt" = clock_timestamp(), "LastErrorCode" = 'leaseExpired',
                "LeaseToken" = NULL, "LeaseOwner" = NULL, "LeaseUntil" = NULL
            FROM exhausted e WHERE m."Id" = e."Id"
            """, [Types(supportedTypes), new NpgsqlParameter("limit", limit)], cancellationToken);
        var token = Guid.NewGuid();
        return await db.Database.SqlQueryRaw<OutboxLease>("""
            WITH candidates AS (
                SELECT "Id" FROM exchange.outbox_messages
                WHERE "ProcessedAt" IS NULL AND "FailedAt" IS NULL AND "Attempts" < 6
                    AND ("AvailableAt" IS NULL OR "AvailableAt" <= clock_timestamp())
                    AND ("LeaseUntil" IS NULL OR "LeaseUntil" <= clock_timestamp())
                    AND "Type" = ANY(@types)
                ORDER BY "OccurredAt", "Id" FOR UPDATE SKIP LOCKED LIMIT @limit
            )
            UPDATE exchange.outbox_messages m SET "LeaseToken" = @token, "LeaseOwner" = @consumer,
                "LeaseUntil" = clock_timestamp() + interval '60 seconds', "Attempts" = m."Attempts" + 1
            FROM candidates c WHERE m."Id" = c."Id"
            RETURNING m."Id" AS "EventId", m."LeaseToken", m."LeaseOwner" AS "Consumer",
                m."Type", m."Payload"::text AS "Payload", m."Attempts" AS "Attempt", m."LeaseUntil"
            """, Types(supportedTypes), new NpgsqlParameter("limit", limit), new NpgsqlParameter("token", token), new NpgsqlParameter("consumer", consumer))
            .ToListAsync(cancellationToken);
    }
    public async Task<bool> RenewAsync(OutboxLease lease, CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE exchange.outbox_messages SET "LeaseUntil" = clock_timestamp() + interval '60 seconds'
            WHERE "Id" = {lease.EventId} AND "LeaseToken" = {lease.LeaseToken} AND "LeaseOwner" = {lease.Consumer}
                AND "LeaseUntil" > clock_timestamp() AND "ProcessedAt" IS NULL AND "FailedAt" IS NULL
            """, cancellationToken) == 1;

    public async Task<bool> CompleteAsync(OutboxLease lease, Func<CancellationToken, Task> persistResult, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(persistResult);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var rows = await db.OutboxMessages.FromSqlInterpolated($"""
            SELECT * FROM exchange.outbox_messages
            WHERE "Id" = {lease.EventId} AND "LeaseToken" = {lease.LeaseToken} AND "LeaseOwner" = {lease.Consumer}
                AND "LeaseUntil" > clock_timestamp() AND "ProcessedAt" IS NULL AND "FailedAt" IS NULL
            FOR UPDATE
            """).ToListAsync(cancellationToken);
        if (rows.Count == 0) return false;
        var message = rows[0];
        var completed = await db.Set<InboxEntryRow>().AnyAsync(x => x.Consumer == lease.Consumer && x.EventId == lease.EventId, cancellationToken);
        if (!completed)
        {
            await persistResult(cancellationToken);
            db.Set<InboxEntryRow>().Add(new() { Consumer = lease.Consumer, EventId = lease.EventId, ProcessedAt = DateTimeOffset.UtcNow });
        }
        message.ProcessedAt = DateTimeOffset.UtcNow; message.LeaseToken = null; message.LeaseOwner = null; message.LeaseUntil = null; message.LastErrorCode = null;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
    public async Task<bool> FailAsync(OutboxLease lease, string errorCode, CancellationToken cancellationToken)
    {
        ValidateName(errorCode); // Deliberately store a code, not exception text or secrets.
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE exchange.outbox_messages SET
                "FailedAt" = CASE WHEN "Attempts" >= 6 THEN clock_timestamp() ELSE NULL END,
                "AvailableAt" = clock_timestamp() + make_interval(secs => CASE "Attempts" WHEN 1 THEN 1 WHEN 2 THEN 5 WHEN 3 THEN 30 WHEN 4 THEN 120 ELSE 600 END),
                "LastErrorCode" = {errorCode}, "LeaseToken" = NULL, "LeaseOwner" = NULL, "LeaseUntil" = NULL
            WHERE "Id" = {lease.EventId} AND "LeaseToken" = {lease.LeaseToken} AND "LeaseOwner" = {lease.Consumer}
                AND "LeaseUntil" > clock_timestamp() AND "ProcessedAt" IS NULL AND "FailedAt" IS NULL
            """, cancellationToken) == 1;
    }
    public async Task<bool> RetryFailedAsync(Guid eventId, CancellationToken cancellationToken)
    {
        if (eventId == Guid.Empty) throw new ArgumentException("Event ID cannot be empty.", nameof(eventId));
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE exchange.outbox_messages SET "FailedAt" = NULL, "Attempts" = 0, "AvailableAt" = clock_timestamp(),
                "LeaseToken" = NULL, "LeaseOwner" = NULL, "LeaseUntil" = NULL, "LastErrorCode" = NULL
            WHERE "Id" = {eventId} AND "FailedAt" IS NOT NULL AND "ProcessedAt" IS NULL
            """, cancellationToken) == 1;
    }
    private static NpgsqlParameter Types(IReadOnlyCollection<string> types) => new("types", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = types.Distinct().ToArray() };
    private static void ValidateName(string value)
    { if (string.IsNullOrWhiteSpace(value) || value.Length > 200 || value.Any(char.IsControl)) throw new ArgumentException("Expected 1..200 non-control characters.", nameof(value)); }
}
