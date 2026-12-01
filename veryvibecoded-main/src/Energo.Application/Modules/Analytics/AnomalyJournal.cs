using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Analytics;

namespace Energo.Application.Modules.Analytics;

public sealed record AnomalyView(Guid Id, long Version, Guid BranchId, string Kind, DateTimeOffset From, DateTimeOffset To,
    AnomalySeverity Severity, string Explanation, AnomalyMetric Metric, AnomalyState Status, Guid RuleId, DateTimeOffset CreatedAt);

public interface IAnomalyJournalStore
{
    Task<AnomalyView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<AnomalyView>> ListAsync(DirectoryFilters filters, BranchSecurity permissions, long water,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken);
    Task<AnomalyView> ExecuteAsync(Guid actorId, string operation, Guid id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<AnomalyView>> command, CancellationToken cancellationToken);
}

public sealed class AnomalyJournal(IAnomalyJournalStore store, IBranchStore snapshots, BranchDirectory branchAccess, ScopedRoleAccess access,
    IAggregateRepository<Anomaly> anomalies, IUnitOfWork unitOfWork, DirectoryCursor cursor)
{
    public Task<DirectoryPage<AnomalyView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken cancellationToken) =>
        snapshots.ReadSnapshotAsync(async () =>
        {
            var at = branchAccess.ReadTime();
            var grants = await AuthorizeAsync(false, cancellationToken);
            var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                directory = "anomalies", actor = branchAccess.ActorId(), filters, grants.Version
            })));
            var current = token is null ? null : cursor.Read(token, binding, at);
            var water = current?.HighWater ?? await store.HighWaterAsync(cancellationToken);
            var items = await store.ListAsync(filters, grants, water, current?.After, at, cancellationToken);
            var limit = filters.Limit;
            var next = items.Count > limit
                ? cursor.Write(water, new(items[limit - 1].CreatedAt, items[limit - 1].Id), current?.ExpiresAt ?? at.AddDays(1), binding)
                : null;
            return new DirectoryPage<AnomalyView>(items.Take(limit).ToArray(), next);
        }, cancellationToken);

    public Task<AnomalyView> GetAsync(Guid id, CancellationToken cancellationToken) => snapshots.ReadSnapshotAsync(async () =>
        await FindAsync(id, await AuthorizeAsync(false, cancellationToken), branchAccess.ReadTime(), cancellationToken), cancellationToken);

    public Task<AnomalyView> AcknowledgeAsync(Guid id, long version, string reason, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("acknowledgeAnomaly", id, version, reason, key, (anomaly, change) => anomaly.Acknowledge(change), cancellationToken);

    public Task<AnomalyView> ResolveAsync(Guid id, long version, string reason, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("resolveAnomaly", id, version, reason, key, (anomaly, change) => anomaly.Resolve(change), cancellationToken);

    private Task<AnomalyView> ExecuteAsync(string operation, Guid id, long version, string reason, AccessCommandKey key,
        Action<Anomaly, ChangeContext> transition, CancellationToken cancellationToken)
    {
        var actor = branchAccess.ActorId();
        var at = branchAccess.ReadTime();
        BranchSecurity? grants = null;
        return store.ExecuteAsync(actor, operation, id, key, at, async () =>
        {
            grants = await AuthorizeAsync(true, cancellationToken);
            await FindAsync(id, grants, at, cancellationToken);
        }, async () =>
        {
            var anomaly = await anomalies.FindAsync(id, cancellationToken) ?? throw NotFound();
            if (anomaly.Version != version)
                throw new AccessCommandException("versionConflict", "Anomaly version changed.", anomaly.Version);
            try { transition(anomaly, new(actor, at, version, reason)); }
            catch (DomainException exception) when (exception.Code == "invalidState")
            {
                throw new AccessCommandException(exception.Code, exception.Message);
            }
            await unitOfWork.CommitAsync(cancellationToken);
            return await FindAsync(id, grants!, at, cancellationToken);
        }, cancellationToken);
    }

    private Task<BranchSecurity> AuthorizeAsync(bool write, CancellationToken cancellationToken) =>
        access.AuthorizeAsync(write ? "analytics.write" : "analytics.read", _ => true, cancellationToken);

    private async Task<AnomalyView> FindAsync(Guid id, BranchSecurity grants, DateTimeOffset at, CancellationToken cancellationToken) =>
        await store.FindAsync(id, grants, at, cancellationToken) ?? throw NotFound();

    private static AccessCommandException NotFound() => new("resourceNotFound", "The anomaly was not found.");
}
