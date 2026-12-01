using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Domain.Modules.Customization;

namespace Energo.Application.Modules.Customization;

public sealed record CatalogView(Guid Id, long Version, string Code, string Name, CatalogKind Kind,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public interface ICatalogStore
{
    Task<T> ReadSnapshotAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken);
    Task<CatalogView?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> HasActiveEntriesAsync(Guid id, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<CatalogView>> ListAsync(DirectoryFilters filters, long highWater,
        DirectoryPosition? after, CancellationToken cancellationToken);
    Task<CatalogView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset now,
        Func<Task> authorize, Func<Task<CatalogView>> command, CancellationToken cancellationToken);
}

public sealed class CatalogService(ICatalogStore store, IAggregateRepository<CatalogDefinition> repository, IUnitOfWork unitOfWork,
    CustomizationAccess access)
{
    public Task<CatalogView> GetAsync(Guid id, CancellationToken cancellationToken) => store.ReadSnapshotAsync(async () =>
    {
        await access.AuthorizeAsync(false, cancellationToken);
        return await FindAsync(id, cancellationToken);
    }, cancellationToken);

    public Task<DirectoryPage<CatalogView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken cancellationToken) =>
        store.ReadSnapshotAsync(() => access.ListAsync("catalogs", filters, token,
            () => store.HighWaterAsync(cancellationToken),
            (water, after) => store.ListAsync(filters, water, after, cancellationToken),
            item => new(item.CreatedAt, item.Id), cancellationToken), cancellationToken);

    public Task<CatalogView> CreateAsync(string code, string name, CatalogKind kind, AccessCommandKey key,
        CancellationToken cancellationToken) =>
        ExecuteAsync("createCatalog", null, key, async (id, at) =>
        {
            var catalog = new CatalogDefinition(Guid.NewGuid(), code, name, kind);
            repository.Add(catalog, new(id, at, 1, "Catalog created"));
            return await CommitAsync(catalog.Id, cancellationToken);
        }, cancellationToken);

    public Task<CatalogView> UpdateAsync(Guid catalogId, long version, string code, string name, CatalogKind kind,
        AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("updateCatalog", catalogId, key, async (id, at) =>
        {
            var catalog = await LoadForChangeAsync(catalogId, version, cancellationToken);
            if (catalog.Code != code.Trim() || catalog.Kind != kind)
                throw new AccessCommandException("immutableField", "The catalog code and kind cannot be changed.");
            catalog.Rename(name, new(id, at, version, "Catalog renamed"));
            return await CommitAsync(catalog.Id, cancellationToken);
        }, cancellationToken);

    public Task<CatalogView> ArchiveAsync(Guid catalogId, long version, string reason, AccessCommandKey key,
        CancellationToken cancellationToken) =>
        ExecuteAsync("archiveCatalog", catalogId, key, async (id, at) =>
        {
            var catalog = await LoadForChangeAsync(catalogId, version, cancellationToken);
            if (await store.HasActiveEntriesAsync(catalogId, cancellationToken))
                throw new AccessCommandException("invalidState", "The catalog still has active entries.");
            catalog.Retire(new(id, at, version, reason), false);
            return await CommitAsync(catalog.Id, cancellationToken);
        }, cancellationToken);

    private Task<CatalogView> ExecuteAsync(string operation, Guid? id, AccessCommandKey key,
        Func<Guid, DateTimeOffset, Task<CatalogView>> command, CancellationToken cancellationToken)
    {
        var actorId = access.ActorId();
        var now = access.ReadTime();
        return store.ExecuteAsync(actorId, operation, id, key, now,
            () => access.AuthorizeAsync(true, cancellationToken), () => command(actorId, now), cancellationToken);
    }

    private async Task<CatalogDefinition> LoadForChangeAsync(Guid id, long expected, CancellationToken cancellationToken)
    {
        var catalog = await repository.FindAsync(id, cancellationToken) ?? throw NotFound();
        if (catalog.Version != expected)
            throw new AccessCommandException("versionConflict", "Catalog version changed.", catalog.Version);
        if (catalog.Archived)
            throw new AccessCommandException("invalidState", "The catalog is archived.");
        return catalog;
    }

    private async Task<CatalogView> CommitAsync(Guid id, CancellationToken cancellationToken)
    {
        await unitOfWork.CommitAsync(cancellationToken);
        return await FindAsync(id, cancellationToken);
    }

    private async Task<CatalogView> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await store.FindAsync(id, cancellationToken) ?? throw NotFound();

    private static AccessCommandException NotFound() => new("resourceNotFound", "Catalog not found.");
}
