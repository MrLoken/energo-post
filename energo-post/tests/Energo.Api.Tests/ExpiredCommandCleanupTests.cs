using Energo.Application.Modules.Exchange;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Energo.Api.Tests;

[Collection("PostgreSQL")]
public sealed class ExpiredCommandCleanupTests(PostgreSqlFixture fixture)
{
    private static IdempotencyRow Receipt(DateTimeOffset expires) => new()
    {
        SubjectId = Guid.NewGuid(), OperationId = "syntheticCleanup", Path = "", Key = Guid.NewGuid().ToString("D"),
        RequestHash = new string('a', 64), ResponseJson = "{}", StatusCode = 200, ExpiresAt = expires
    };

    [PostgreSqlFact]
    public async Task Bounded_cleanup_removes_only_expired_receipts_and_is_repeatable()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EnergoDbContext>();
        var first = Receipt(new DateTimeOffset(1900, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var second = Receipt(first.ExpiresAt.AddDays(1));
        var active = Receipt(DateTimeOffset.UtcNow.AddDays(7));
        db.Set<IdempotencyRow>().AddRange(first, second, active); await db.SaveChangesAsync();
        var store = scope.ServiceProvider.GetRequiredService<IExpiredCommandStore>();
        Assert.Equal(1, await store.DeleteBatchAsync(1, default));
        Assert.False(await db.Set<IdempotencyRow>().AnyAsync(x => x.SubjectId == first.SubjectId));
        Assert.True(await db.Set<IdempotencyRow>().AnyAsync(x => x.SubjectId == second.SubjectId));
        await scope.ServiceProvider.GetRequiredService<ExpiredCommandCleanup>().RunAsync(default);
        Assert.False(await db.Set<IdempotencyRow>().AnyAsync(x => x.SubjectId == second.SubjectId));
        Assert.True(await db.Set<IdempotencyRow>().AnyAsync(x => x.SubjectId == active.SubjectId));
        await store.DeleteBatchAsync(500, default);
        Assert.True(await db.Set<IdempotencyRow>().AnyAsync(x => x.SubjectId == active.SubjectId));
    }

    [PostgreSqlFact]
    public async Task Inflight_command_lock_defers_cleanup_without_waiting_or_deleting_its_receipt()
    {
        await using var commandScope = fixture.Services.CreateAsyncScope();
        var db = commandScope.ServiceProvider.GetRequiredService<EnergoDbContext>();
        var receipt = Receipt(DateTimeOffset.UtcNow.AddDays(-1));
        db.Set<IdempotencyRow>().Add(receipt); await db.SaveChangesAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(2849534839425332102)");
        await using var cleanupScope = fixture.Services.CreateAsyncScope();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Assert.Equal(0, await cleanupScope.ServiceProvider.GetRequiredService<ExpiredCommandCleanup>().RunAsync(timeout.Token));
        Assert.True(await db.Set<IdempotencyRow>().AnyAsync(x => x.SubjectId == receipt.SubjectId));
        await transaction.RollbackAsync();
        await cleanupScope.ServiceProvider.GetRequiredService<ExpiredCommandCleanup>().RunAsync(default);
        Assert.False(await db.Set<IdempotencyRow>().AnyAsync(x => x.SubjectId == receipt.SubjectId));
    }

    [PostgreSqlFact]
    public async Task Cleanup_rejects_unbounded_batch_sizes()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IExpiredCommandStore>();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => store.DeleteBatchAsync(0, default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => store.DeleteBatchAsync(501, default));
    }
}
