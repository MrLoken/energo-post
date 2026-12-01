using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Energo.Api.Tests;

[Collection("PostgreSQL")]
public sealed class AuditHistoryTests(PostgreSqlFixture fixture)
{
    [PostgreSqlFact]
    public async Task Audit_accepts_append_but_rejects_update_and_delete_even_through_direct_sql()
    {
        var id = Guid.NewGuid();
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EnergoDbContext>();
            db.Set<AuditEntryRow>().Add(new()
            {
                Id = id, ActorId = Guid.NewGuid(), EntityId = Guid.NewGuid(), EntityType = "Synthetic",
                Action = "created", Reason = "Immutable history test", Version = 1, OccurredAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EnergoDbContext>();
            var update = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE exchange.audit_entry SET \"Reason\" = 'Altered' WHERE \"Id\" = {id}"));
            Assert.Equal("55000", update.SqlState);
            var delete = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM exchange.audit_entry WHERE \"Id\" = {id}"));
            Assert.Equal("55000", delete.SqlState);
            Assert.Equal("Immutable history test", (await db.Set<AuditEntryRow>().AsNoTracking().SingleAsync(x => x.Id == id)).Reason);
        }
    }

    [PostgreSqlFact]
    public async Task Audit_rejects_truncate_and_preserves_existing_history()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EnergoDbContext>();
        var before = await db.Set<AuditEntryRow>().CountAsync();
        // Always roll back: even a missing trigger must not destroy other test history.
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            try
            {
                var error = await Assert.ThrowsAsync<PostgresException>(() =>
                    db.Database.ExecuteSqlRawAsync("TRUNCATE TABLE exchange.audit_entry"));
                Assert.Equal("55000", error.SqlState);
            }
            finally { await transaction.RollbackAsync(); }
        }
        Assert.Equal(before, await db.Set<AuditEntryRow>().CountAsync());
    }
}
