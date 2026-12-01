using Energo.Application.Abstractions;
using Energo.Application.Modules.Exchange;
using Energo.Domain.Common;
using Energo.Domain.Modules.Registry;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Energo.Api.Tests;

[Collection("PostgreSQL")]
public sealed class OutboxTests(PostgreSqlFixture fixture)
{
    private async Task<(Guid Id, string Type)> Enqueue()
    {
        await using var scope = fixture.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<EnergoDbContext>();
        var id = Guid.NewGuid(); var type = "test." + id.ToString("N");
        db.OutboxMessages.Add(new() { Id = id, Type = type, Payload = "{}", OccurredAt = DateTimeOffset.UtcNow }); await db.SaveChangesAsync(); return (id, type);
    }
    private async Task<T> Use<T>(Func<IOutboxStore, Task<T>> operation)
    { await using var scope = fixture.Services.CreateAsyncScope(); return await operation(scope.ServiceProvider.GetRequiredService<IOutboxStore>()); }
    private async Task<OutboxLease> Claim(string type) => Assert.Single(await Use(store => store.ClaimAsync("test-pipeline", [type], 1, default)));
    private async Task<OutboxMessage> Read(Guid id)
    { await using var scope = fixture.Services.CreateAsyncScope(); return await scope.ServiceProvider.GetRequiredService<EnergoDbContext>().OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == id); }

    [PostgreSqlFact] public async Task Concurrent_claims_are_disjoint_and_unknown_types_are_not_claimed()
    {
        var item = await Enqueue();
        var claims = await Task.WhenAll(Use(store => store.ClaimAsync("worker-a", [item.Type], 10, default)), Use(store => store.ClaimAsync("worker-b", [item.Type], 10, default)));
        var lease = Assert.Single(claims.SelectMany(x => x)); Assert.Equal(item.Id, lease.EventId); Assert.Equal(1, lease.Attempt);
        var unsupported = await Enqueue();
        Assert.Empty(await Use(store => store.ClaimAsync("worker-c", [item.Type], 1, default)));
        Assert.Equal(0, (await Read(unsupported.Id)).Attempts);
    }
    [PostgreSqlFact] public async Task Expired_lease_cannot_renew_complete_or_fail_after_reclaim()
    {
        var item = await Enqueue(); var stale = await Claim(item.Type);
        await using (var scope = fixture.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<EnergoDbContext>().Database.ExecuteSqlInterpolatedAsync($"UPDATE exchange.outbox_messages SET \"LeaseUntil\" = clock_timestamp() - interval '1 second' WHERE \"Id\" = {item.Id}");
        var current = await Claim(item.Type); Assert.NotEqual(stale.LeaseToken, current.LeaseToken); Assert.Equal(2, current.Attempt);
        Assert.False(await Use(store => store.RenewAsync(stale, default)));
        Assert.False(await Use(store => store.FailAsync(stale, "lateFailure", default)));
        var invoked = false;
        Assert.False(await Use(store => store.CompleteAsync(stale, _ => { invoked = true; return Task.CompletedTask; }, default))); Assert.False(invoked);
        Assert.True(await Use(store => store.RenewAsync(current, default)));
    }
    [PostgreSqlFact] public async Task Completion_commits_effects_inbox_and_acknowledgement_once()
    {
        var item = await Enqueue(); var lease = await Claim(item.Type); var region = new Region(Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Outbox effect");
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IOutboxStore>();
            Assert.True(await store.CompleteAsync(lease, async ct =>
            {
                scope.ServiceProvider.GetRequiredService<IAggregateRepository<Region>>().Add(region, new(Guid.NewGuid(), DateTimeOffset.UtcNow, 1, "From event"));
                await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(ct);
            }, default));
        }
        Assert.NotNull((await Read(item.Id)).ProcessedAt);
        var invoked = false; Assert.False(await Use(store => store.CompleteAsync(lease, _ => { invoked = true; return Task.CompletedTask; }, default))); Assert.False(invoked);
        await using var check = fixture.Services.CreateAsyncScope(); var db = check.ServiceProvider.GetRequiredService<EnergoDbContext>();
        Assert.True(await db.Set<RegionRow>().AnyAsync(r => r.Id == region.Id)); Assert.True(await db.Set<InboxEntryRow>().AnyAsync(i => i.EventId == item.Id && i.Consumer == lease.Consumer));
    }
    [PostgreSqlFact] public async Task Failed_callback_rolls_back_its_saved_effects_and_keeps_event_unprocessed()
    {
        var item = await Enqueue(); var lease = await Claim(item.Type); var region = new Region(Guid.NewGuid(), Guid.NewGuid().ToString("N"), "Rollback effect");
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IOutboxStore>();
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.CompleteAsync(lease, async ct =>
            {
                scope.ServiceProvider.GetRequiredService<IAggregateRepository<Region>>().Add(region, new(Guid.NewGuid(), DateTimeOffset.UtcNow, 1, "From event"));
                await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(ct); throw new InvalidOperationException("Synthetic failure after save");
            }, default));
        }
        Assert.Null((await Read(item.Id)).ProcessedAt);
        await using var check = fixture.Services.CreateAsyncScope(); var db = check.ServiceProvider.GetRequiredService<EnergoDbContext>();
        Assert.False(await db.Set<RegionRow>().AnyAsync(r => r.Id == region.Id)); Assert.False(await db.Set<InboxEntryRow>().AnyAsync(i => i.EventId == item.Id));
        Assert.True(await Use(store => store.FailAsync(lease, "testFailure", default)));
    }
    [PostgreSqlFact] public async Task Retry_backoff_exhaustion_and_manual_retry_are_persisted()
    {
        var item = await Enqueue(); int[] delays = [1, 5, 30, 120, 600];
        for (var attempt = 1; attempt <= 6; attempt++)
        {
            var lease = await Claim(item.Type); Assert.Equal(attempt, lease.Attempt);
            Assert.True(await Use(store => store.FailAsync(lease, "temporaryFailure", default)));
            var state = await Read(item.Id); Assert.Null(state.LeaseToken);
            if (attempt < 6)
            {
                Assert.Null(state.FailedAt); Assert.InRange((state.AvailableAt!.Value - DateTimeOffset.UtcNow).TotalSeconds, delays[attempt - 1] - 2, delays[attempt - 1] + 1);
                await using var scope = fixture.Services.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<EnergoDbContext>().Database.ExecuteSqlInterpolatedAsync($"UPDATE exchange.outbox_messages SET \"AvailableAt\" = clock_timestamp() - interval '1 second' WHERE \"Id\" = {item.Id}");
            }
            else Assert.NotNull(state.FailedAt);
        }
        Assert.Empty(await Use(store => store.ClaimAsync("test-pipeline", [item.Type], 1, default)));
        Assert.True(await Use(store => store.RetryFailedAsync(item.Id, default)));
        Assert.Equal(1, (await Claim(item.Type)).Attempt);
    }
    [PostgreSqlFact] public async Task Crash_on_last_attempt_becomes_failed_after_lease_expiration()
    {
        var item = await Enqueue();
        await using (var scope = fixture.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<EnergoDbContext>().Database.ExecuteSqlInterpolatedAsync($"UPDATE exchange.outbox_messages SET \"Attempts\" = 6, \"LeaseUntil\" = clock_timestamp() - interval '1 second' WHERE \"Id\" = {item.Id}");
        Assert.Empty(await Use(store => store.ClaimAsync("test-pipeline", [item.Type], 1, default)));
        var result = await Read(item.Id); Assert.NotNull(result.FailedAt); Assert.Equal("leaseExpired", result.LastErrorCode);
    }

    [PostgreSqlFact] public async Task Locked_exhausted_event_does_not_block_claiming_another_ready_event()
    {
        var exhausted = await Enqueue(); var ready = await Enqueue();
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EnergoDbContext>();
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE exchange.outbox_messages SET \"Attempts\" = 6 WHERE \"Id\" = {exhausted.Id}");
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.OutboxMessages.FromSqlInterpolated($"SELECT * FROM exchange.outbox_messages WHERE \"Id\" = {exhausted.Id} FOR UPDATE").ToListAsync();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var leases = await Use(store => store.ClaimAsync("test-pipeline", [exhausted.Type, ready.Type], 10, deadline.Token));
        Assert.Equal(ready.Id, Assert.Single(leases).EventId);
        await transaction.RollbackAsync();
        Assert.Empty(await Use(store => store.ClaimAsync("test-pipeline", [exhausted.Type], 10, default)));
        Assert.NotNull((await Read(exhausted.Id)).FailedAt);
    }
}
