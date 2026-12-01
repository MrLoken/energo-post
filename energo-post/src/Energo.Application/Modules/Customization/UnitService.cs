using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Calculation;

namespace Energo.Application.Modules.Customization;

public sealed record UnitView(Guid Id, long Version, string Code, string Name, int Dimension, decimal ToBaseFactor,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public interface IUnitStore
{
    Task<T> ReadSnapshotAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken);
    Task<UnitView?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> IsInUseAsync(Guid id, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<UnitView>> ListAsync(DirectoryFilters filters, long highWater,
        DirectoryPosition? after, CancellationToken cancellationToken);
    Task<UnitView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset now,
        Func<Task> authorize, Func<Task<UnitView>> command, CancellationToken cancellationToken);
}

public sealed class UnitService(IUnitStore store, IAggregateRepository<UnitDefinition> repository, IUnitOfWork unitOfWork,
    CustomizationAccess access)
{
    public Task<UnitView> GetAsync(Guid id, CancellationToken cancellationToken) => store.ReadSnapshotAsync(async () =>
    {
        await access.AuthorizeAsync(false, cancellationToken);
        return await FindAsync(id, cancellationToken);
    }, cancellationToken);

    public Task<DirectoryPage<UnitView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken cancellationToken) =>
        store.ReadSnapshotAsync(() => access.ListAsync("units", filters, token,
            () => store.HighWaterAsync(cancellationToken),
            (water, after) => store.ListAsync(filters, water, after, cancellationToken),
            item => new(item.CreatedAt, item.Id), cancellationToken), cancellationToken);

    public Task<UnitView> CreateAsync(string code, string name, Dimension dimension, decimal factor, AccessCommandKey key,
        CancellationToken cancellationToken) =>
        ExecuteAsync("createUnit", null, key, async (id, at) =>
        {
            if (factor <= 0) throw new AccessCommandException("invalidUnit", "The conversion factor must be positive.");
            var unit = new UnitDefinition(Guid.NewGuid(), code, name, dimension, factor);
            repository.Add(unit, new(id, at, 1, "Unit created"));
            return await CommitAsync(unit.Id, cancellationToken);
        }, cancellationToken);

    public Task<UnitView> ArchiveAsync(Guid unitId, long version, string reason, AccessCommandKey key,
        CancellationToken cancellationToken) =>
        ExecuteAsync("archiveUnit", unitId, key, async (id, at) =>
        {
            var unit = await LoadForChangeAsync(unitId, version, cancellationToken);
            if (await store.IsInUseAsync(unitId, cancellationToken))
                throw new AccessCommandException("invalidState", "An active definition still uses this unit.");
            unit.Retire(new(id, at, version, reason), false);
            return await CommitAsync(unit.Id, cancellationToken);
        }, cancellationToken);

    private Task<UnitView> ExecuteAsync(string operation, Guid? id, AccessCommandKey key,
        Func<Guid, DateTimeOffset, Task<UnitView>> command, CancellationToken cancellationToken)
    {
        var actorId = access.ActorId();
        var now = access.ReadTime();
        return store.ExecuteAsync(actorId, operation, id, key, now,
            () => access.AuthorizeAsync(true, cancellationToken), () => command(actorId, now), cancellationToken);
    }

    private async Task<UnitDefinition> LoadForChangeAsync(Guid id, long expected, CancellationToken cancellationToken)
    {
        var unit = await repository.FindAsync(id, cancellationToken) ?? throw NotFound();
        if (unit.Version != expected)
            throw new AccessCommandException("versionConflict", "Unit version changed.", unit.Version);
        if (unit.Archived)
            throw new AccessCommandException("invalidState", "The unit is archived.");
        return unit;
    }

    private async Task<UnitView> CommitAsync(Guid id, CancellationToken cancellationToken)
    {
        await unitOfWork.CommitAsync(cancellationToken);
        return await FindAsync(id, cancellationToken);
    }

    private async Task<UnitView> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await store.FindAsync(id, cancellationToken) ?? throw NotFound();

    private static AccessCommandException NotFound() => new("resourceNotFound", "Unit not found.");
}
