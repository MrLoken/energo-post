using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Calculation;

namespace Energo.Application.Modules.Customization;

public sealed record ResourceView(Guid Id, long Version, string Code, string Name, int Dimension, Guid BaseUnitId,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public interface IResourceStore
{
    Task<T> ReadSnapshotAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken);
    Task<ResourceView?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> IsInUseAsync(Guid id, DateTimeOffset at, CancellationToken cancellationToken);
    Task<Unit?> FindBaseUnitAsync(Guid id, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<ResourceView>> ListAsync(DirectoryFilters filters, long highWater,
        DirectoryPosition? after, CancellationToken cancellationToken);
    Task<ResourceView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset now,
        Func<Task> authorize, Func<Task<ResourceView>> command, CancellationToken cancellationToken);
}

public sealed class ResourceService(IResourceStore store, IAggregateRepository<ResourceDefinition> repository, IUnitOfWork unitOfWork,
    CustomizationAccess access)
{
    public Task<ResourceView> GetAsync(Guid id, CancellationToken cancellationToken) => store.ReadSnapshotAsync(async () =>
    {
        await access.AuthorizeAsync(false, cancellationToken);
        return await FindAsync(id, cancellationToken);
    }, cancellationToken);

    public Task<DirectoryPage<ResourceView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken cancellationToken) =>
        store.ReadSnapshotAsync(() => access.ListAsync("resources", filters, token,
            () => store.HighWaterAsync(cancellationToken),
            (water, after) => store.ListAsync(filters, water, after, cancellationToken),
            item => new(item.CreatedAt, item.Id), cancellationToken), cancellationToken);

    public Task<ResourceView> CreateAsync(string code, string name, Dimension dimension, Guid baseUnitId, AccessCommandKey key,
        CancellationToken cancellationToken) =>
        ExecuteAsync("createResource", null, key, async (id, at) =>
        {
            var baseUnit = await store.FindBaseUnitAsync(baseUnitId, cancellationToken);
            if (baseUnit is null || baseUnit.Dimension != dimension)
                throw new AccessCommandException("invalidUnit", "The active base unit must have the same dimension as the resource.");
            var resource = new ResourceDefinition(Guid.NewGuid(), code, name, baseUnit);
            repository.Add(resource, new(id, at, 1, "Resource created"));
            return await CommitAsync(resource.Id, cancellationToken);
        }, cancellationToken);

    public Task<ResourceView> ArchiveAsync(Guid resourceId, long version, string reason, AccessCommandKey key,
        CancellationToken cancellationToken) =>
        ExecuteAsync("archiveResource", resourceId, key, async (id, at) =>
        {
            var resource = await LoadForChangeAsync(resourceId, version, cancellationToken);
            if (await store.IsInUseAsync(resourceId, at, cancellationToken))
                throw new AccessCommandException("invalidState", "An active definition still uses this resource.");
            resource.Retire(new(id, at, version, reason));
            return await CommitAsync(resource.Id, cancellationToken);
        }, cancellationToken);

    private Task<ResourceView> ExecuteAsync(string operation, Guid? id, AccessCommandKey key,
        Func<Guid, DateTimeOffset, Task<ResourceView>> command, CancellationToken cancellationToken)
    {
        var actorId = access.ActorId();
        var now = access.ReadTime();
        return store.ExecuteAsync(actorId, operation, id, key, now,
            () => access.AuthorizeAsync(true, cancellationToken), () => command(actorId, now), cancellationToken);
    }

    private async Task<ResourceDefinition> LoadForChangeAsync(Guid id, long expected, CancellationToken cancellationToken)
    {
        var resource = await repository.FindAsync(id, cancellationToken) ?? throw NotFound();
        if (resource.Version != expected)
            throw new AccessCommandException("versionConflict", "Resource version changed.", resource.Version);
        if (resource.Archived)
            throw new AccessCommandException("invalidState", "The resource is archived.");
        return resource;
    }

    private async Task<ResourceView> CommitAsync(Guid id, CancellationToken cancellationToken)
    {
        await unitOfWork.CommitAsync(cancellationToken);
        return await FindAsync(id, cancellationToken);
    }

    private async Task<ResourceView> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await store.FindAsync(id, cancellationToken) ?? throw NotFound();

    private static AccessCommandException NotFound() => new("resourceNotFound", "Resource not found.");
}
