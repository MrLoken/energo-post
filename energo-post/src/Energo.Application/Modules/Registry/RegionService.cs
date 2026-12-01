using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Registry;

namespace Energo.Application.Modules.Registry;

public sealed record RegionView(Guid Id, long Version, string Code, string Name, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt, bool Archived);

public interface IRegionStore
{
    Task<T> ReadSnapshotAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<RegionView>> ListAsync(DirectoryFilters filters, bool network, Guid[] allowedRegions, long highWater,
        DirectoryPosition? after, DateTimeOffset now, CancellationToken cancellationToken);
    Task<RegionView?> FindViewAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> HasActiveBranchesAsync(Guid id, DateTimeOffset now, CancellationToken cancellationToken);
    Task<RegionView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset now,
        Func<Task> authorize, Func<Task<RegionView>> command, CancellationToken cancellationToken);
}

public sealed class RegionService(IRegionStore store, IAggregateRepository<Region> regions, IUnitOfWork unitOfWork,
    ICurrentAccessReader access, IRoleAdministrationStore locations, ICurrentActor actor, IClock clock, DirectoryCursor cursor, IntegrationTokens integration)
{
    public Task<DirectoryPage<RegionView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken cancellationToken) =>
        store.ReadSnapshotAsync(async () =>
        {
            var id = ActorId();
            var now = ReadTime();
            var scopes = await GetScopesAsync(id, false, cancellationToken);
            var network = scopes.Items.Any(x => x.Kind == ScopeKind.Network);
            var visible = await VisibleRegionsAsync(scopes.Items, network, now, cancellationToken);
            var stamp = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                directory = "regions", id, filters, visible,
                scopes.Version
            })));
            var current = token is null ? null : cursor.Read(token, stamp, now);
            var highWater = current?.HighWater ?? await store.HighWaterAsync(cancellationToken);
            var items = await store.ListAsync(filters, network, visible, highWater, current?.After, now, cancellationToken);
            var next = items.Count > filters.Limit
                ? cursor.Write(highWater, new(items[filters.Limit - 1].CreatedAt, items[filters.Limit - 1].Id),
                    current?.ExpiresAt ?? now.AddDays(1), stamp)
                : null;
            return new DirectoryPage<RegionView>(items.Take(filters.Limit).ToArray(), next);
        }, cancellationToken);

    public Task<RegionView> GetAsync(Guid id, CancellationToken cancellationToken) =>
        store.ReadSnapshotAsync(async () =>
        {
            var scopes = await GetScopesAsync(ActorId(), false, cancellationToken);
            var network = scopes.Items.Any(x => x.Kind == ScopeKind.Network);
            if (!network && !(await VisibleRegionsAsync(scopes.Items, false, ReadTime(), cancellationToken)).Contains(id))
                throw NotFound();
            return await store.FindViewAsync(id, cancellationToken) ?? throw NotFound();
        }, cancellationToken);

    public Task<RegionView> CreateAsync(string code, string name, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("createRegion", null, key, async (actorId, now) =>
        {
            var region = new Region(Guid.NewGuid(), code, name);
            regions.Add(region, new(actorId, now, 1, "Region created"));
            await unitOfWork.CommitAsync(cancellationToken);
            return await store.FindViewAsync(region.Id, cancellationToken) ?? throw NotFound();
        }, cancellationToken);

    public Task<RegionView> UpdateAsync(Guid id, long expected, string code, string name, AccessCommandKey key,
        CancellationToken cancellationToken) =>
        ExecuteAsync("updateRegion", id, key, async (actorId, now) =>
        {
            var region = await LoadForChangeAsync(id, expected, cancellationToken);
            if (!string.Equals(region.Code, code.Trim(), StringComparison.Ordinal))
                throw new AccessCommandException("immutableField", "The region code cannot be changed.");
            region.Rename(name, new(actorId, now, expected, "Region updated"));
            await unitOfWork.CommitAsync(cancellationToken);
            return await store.FindViewAsync(id, cancellationToken) ?? throw NotFound();
        }, cancellationToken);

    public Task<RegionView> ArchiveAsync(Guid id, long expected, string reason, AccessCommandKey key,
        CancellationToken cancellationToken) =>
        ExecuteAsync("archiveRegion", id, key, async (actorId, now) =>
        {
            var region = await LoadForChangeAsync(id, expected, cancellationToken);
            if (await store.HasActiveBranchesAsync(id, now, cancellationToken))
                throw new AccessCommandException("invalidState", "The region still has active branches.");
            region.Retire(false, new(actorId, now, expected, reason));
            await unitOfWork.CommitAsync(cancellationToken);
            return await store.FindViewAsync(id, cancellationToken) ?? throw NotFound();
        }, cancellationToken);

    private Task<RegionView> ExecuteAsync(string operation, Guid? regionId, AccessCommandKey key,
        Func<Guid, DateTimeOffset, Task<RegionView>> command, CancellationToken cancellationToken)
    {
        var id = ActorId();
        var now = ReadTime();
        return store.ExecuteAsync(id, operation, regionId, key, now, async () =>
        {
            var scopes = await GetScopesAsync(id, true, cancellationToken);
            if (scopes.Items.Any(x => x.Kind == ScopeKind.Network)) return;
            if (regionId is null)
                throw new AccessCommandException("permissionDenied", "Network write access is required to create a region.");
            if (!scopes.Items.Any(x => x.Kind == ScopeKind.Region && x.RegionId == regionId))
                throw NotFound();
        }, () => command(id, now), cancellationToken);
    }

    private async Task<(AccessScope[] Items, string Version)> GetScopesAsync(Guid id, bool write, CancellationToken cancellationToken)
    {
        if (actor.IntegrationTokenId is { } tokenId)
        {
            var token = await integration.AuthorizeAsync(tokenId, id, write ? "registry.write" : "registry.read",
                role => !write || CanWrite(role), cancellationToken);
            if (token is null) throw new AccessCommandException("permissionDenied", "Token does not grant access to this operation.");
            return ([token.Scope], token.Id.ToString("D"));
        }

        if (await access.FindUserAsync(id, cancellationToken) is null)
            throw new AccessCommandException("unauthenticated", "Authentication required.");
        var roles = await access.ListAssignmentsAsync(id, cancellationToken);
        var permitted = roles.Where(x => !x.Archived && (!write || CanWrite(x.Role))).OrderBy(x => x.Id).ToArray();
        if (permitted.Length == 0)
            throw new AccessCommandException("permissionDenied", "Registry access is required.");
        return (permitted.Select(x => x.Scope).ToArray(), JsonSerializer.Serialize(permitted.Select(x => new { x.Id, x.Version })));
    }

    private static bool CanWrite(Role role) => role is Role.Manager or Role.RegionalManager or Role.Administrator;

    private async Task<Guid[]> VisibleRegionsAsync(AccessScope[] scopes, bool network, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (network) return [];
        var regionsFromGrants = scopes.Where(x => x.Kind == ScopeKind.Region).Select(x => x.RegionId!.Value);
        var branchIds = scopes.SelectMany(x => x.BranchIds).Distinct().ToArray();
        var branches = branchIds.Length == 0 ? [] : await locations.LocateBranchesAsync(branchIds, now, false, cancellationToken);
        return regionsFromGrants.Concat(branches.Select(x => x.RegionId)).Distinct().Order().ToArray();
    }

    private async Task<Region> LoadForChangeAsync(Guid id, long expected, CancellationToken cancellationToken)
    {
        var region = await regions.FindAsync(id, cancellationToken) ?? throw NotFound();
        if (region.Version != expected)
            throw new AccessCommandException("versionConflict", "Region version changed.", region.Version);
        if (region.Archived)
            throw new AccessCommandException("invalidState", "The region is archived.");
        return region;
    }

    private Guid ActorId() => actor.IsAuthenticated && actor.UserId is { } id
        ? id : throw new AccessCommandException("unauthenticated", "Authentication required.");

    private DateTimeOffset ReadTime()
    {
        var now = clock.UtcNow;
        return now.AddTicks(-(now.Ticks % 10));
    }

    private static AccessCommandException NotFound() => new("resourceNotFound", "Region not found.");
}
