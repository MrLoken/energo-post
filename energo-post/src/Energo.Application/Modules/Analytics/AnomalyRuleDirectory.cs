using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Registry;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Analytics;

namespace Energo.Application.Modules.Analytics;

public sealed record AnomalyRuleView(Guid Id, long Version, string Name, AnomalyRuleKind Kind, Guid? ResourceId,
    ScopeKind ScopeKind, Guid? RegionId, Guid[] BranchIds, decimal Threshold, int MinimumHistoryPeriods, bool Enabled,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public interface IAnomalyRuleStore
{
    Task<AnomalyRuleView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<AnomalyRuleView>> ListAsync(DirectoryFilters filters, BranchSecurity permissions, long water,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken);
    Task<bool> ResourceIsActiveAsync(Guid id, CancellationToken cancellationToken);
    Task<AnomalyRuleView> ExecuteAsync(Guid actorId, string operation, Guid? target, AccessCommandKey key, DateTimeOffset at, int status,
        Func<Task> authorize, Func<Task<AnomalyRuleView>> command, CancellationToken cancellationToken);
}

public sealed class AnomalyRuleDirectory(IAnomalyRuleStore store, IBranchStore snapshots, IRoleAdministrationStore locations,
    BranchDirectory branchAccess, ScopedRoleAccess access, IAggregateRepository<AnomalyRule> rules, IUnitOfWork unitOfWork, DirectoryCursor cursor)
{
    public Task<DirectoryPage<AnomalyRuleView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken cancellationToken) =>
        snapshots.ReadSnapshotAsync(async () =>
        {
            var at = branchAccess.ReadTime();
            var grants = await AuthorizeAsync(false, cancellationToken);
            var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                directory = "anomalyRules", actor = branchAccess.ActorId(), filters, grants.Version
            })));
            var page = token is null ? null : cursor.Read(token, binding, at);
            var water = page?.HighWater ?? await store.HighWaterAsync(cancellationToken);
            var items = await store.ListAsync(filters, grants, water, page?.After, at, cancellationToken);
            var limit = filters.Limit;
            var next = items.Count > limit
                ? cursor.Write(water, new(items[limit - 1].CreatedAt, items[limit - 1].Id), page?.ExpiresAt ?? at.AddDays(1), binding)
                : null;
            return new DirectoryPage<AnomalyRuleView>(items.Take(limit).ToArray(), next);
        }, cancellationToken);

    public Task<AnomalyRuleView> GetAsync(Guid id, CancellationToken cancellationToken) => snapshots.ReadSnapshotAsync(async () =>
        await FindAsync(id, await AuthorizeAsync(false, cancellationToken), branchAccess.ReadTime(), cancellationToken), cancellationToken);

    public Task<AnomalyRuleView> CreateAsync(AnomalyRuleSettings settings, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("createAnomalyRule", null, key, 201, settings, (actor, at) =>
        {
            var rule = new AnomalyRule(Guid.NewGuid(), settings);
            rules.Add(rule, new(actor, at, 1, "Anomaly rule created"));
            return Task.FromResult(rule.Id);
        }, cancellationToken);

    public Task<AnomalyRuleView> UpdateAsync(Guid id, long version, AnomalyRuleSettings settings, AccessCommandKey key,
        CancellationToken cancellationToken) => ExecuteAsync("updateAnomalyRule", id, key, 200, settings, async (actor, at) =>
    {
        var rule = await LoadAsync(id, version, cancellationToken);
        rule.Update(settings, new(actor, at, version, "Anomaly rule updated"));
        return rule.Id;
    }, cancellationToken);

    public Task<AnomalyRuleView> ArchiveAsync(Guid id, long version, string reason, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("archiveAnomalyRule", id, key, 200, null, async (actor, at) =>
        {
            var rule = await LoadAsync(id, version, cancellationToken);
            rule.Retire(new(actor, at, version, reason));
            return rule.Id;
        }, cancellationToken);

    private Task<AnomalyRuleView> ExecuteAsync(string operation, Guid? target, AccessCommandKey key, int status,
        AnomalyRuleSettings? settings, Func<Guid, DateTimeOffset, Task<Guid>> command, CancellationToken cancellationToken)
    {
        var actor = branchAccess.ActorId();
        var at = branchAccess.ReadTime();
        BranchSecurity? grants = null;
        return store.ExecuteAsync(actor, operation, target, key, at, status, async () =>
        {
            grants = await AuthorizeAsync(true, cancellationToken);
            if (target is { } id) await FindAsync(id, grants, at, cancellationToken);
            if (settings is not null)
                await RequireScopeAsync(settings.Scope, grants, at, cancellationToken);
        }, async () =>
        {
            if (settings?.ResourceId is { } resource && !await store.ResourceIsActiveAsync(resource, cancellationToken))
                throw NotFound();
            var id = await command(actor, at);
            await unitOfWork.CommitAsync(cancellationToken);
            return await FindAsync(id, grants!, at, cancellationToken);
        }, cancellationToken);
    }

    private async Task RequireScopeAsync(AccessScope target, BranchSecurity grants, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var network = grants.Scopes.Any(scope => scope.Kind == ScopeKind.Network);
        switch (target.Kind)
        {
            case ScopeKind.Network when network:
                return;
            case ScopeKind.Region when target.RegionId is { } region:
                if ((network || grants.Scopes.Any(scope => scope.Kind == ScopeKind.Region && scope.RegionId == region))
                    && await locations.IsActiveRegionAsync(region, cancellationToken))
                    return;
                break;
            case ScopeKind.Branches:
                var branches = await locations.LocateBranchesAsync(target.BranchIds.ToArray(), at, true, cancellationToken);
                if (branches.Count == target.BranchIds.Count && branches.All(grants.Covers)) return;
                break;
        }
        throw NotFound();
    }

    private Task<BranchSecurity> AuthorizeAsync(bool write, CancellationToken cancellationToken) =>
        access.AuthorizeAsync(write ? "analytics.write" : "analytics.read", _ => true, cancellationToken);

    private async Task<AnomalyRuleView> FindAsync(Guid id, BranchSecurity grants, DateTimeOffset at, CancellationToken cancellationToken) =>
        await store.FindAsync(id, grants, at, cancellationToken) ?? throw NotFound();

    private async Task<AnomalyRule> LoadAsync(Guid id, long version, CancellationToken cancellationToken)
    {
        var rule = await rules.FindAsync(id, cancellationToken) ?? throw NotFound();
        if (rule.Version != version)
            throw new AccessCommandException("versionConflict", "Anomaly rule version changed.", rule.Version);
        if (rule.Archived) throw new AccessCommandException("invalidState", "The anomaly rule is archived.");
        return rule;
    }

    private static AccessCommandException NotFound() => new("resourceNotFound", "Anomaly rule, resource or scope was not found.");
}
