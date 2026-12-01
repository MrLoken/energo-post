using Energo.Application.Modules.Exchange;
using Energo.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Energo.Infrastructure.Exchange;

internal sealed class PostgresExpiredCommandStore(EnergoDbContext db) : IExpiredCommandStore
{
    public async Task<int> DeleteBatchAsync(int limit, CancellationToken cancellationToken)
    {
        if (limit is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(limit));
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Same lock as AccessCommandTransaction: do not remove a receipt already loaded by a command.
        var acquired = await db.Database.SqlQuery<bool>(
            $"SELECT pg_try_advisory_xact_lock(2849534839425332102) AS \"Value\"").SingleAsync(cancellationToken);
        if (!acquired) return 0;
        var deleted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            WITH expired AS (
                SELECT "SubjectId", "OperationId", "Path", "Key" FROM exchange.idempotency
                WHERE "ExpiresAt" <= statement_timestamp()
                ORDER BY "ExpiresAt", "SubjectId", "OperationId", "Path", "Key"
                FOR UPDATE SKIP LOCKED LIMIT {limit}
            )
            DELETE FROM exchange.idempotency i USING expired e
            WHERE i."SubjectId" = e."SubjectId" AND i."OperationId" = e."OperationId"
                AND i."Path" = e."Path" AND i."Key" = e."Key"
            """, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return deleted;
    }
}
