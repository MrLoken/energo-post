using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Calculation;
using Energo.Application.Modules.Customization;
using Energo.Domain.Common;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Registry;

namespace Energo.Application.Modules.Registry;

public sealed record SpaceInput(Guid BranchId, string Name, int Floor, decimal Area, IReadOnlyDictionary<Guid, FieldValue> Fields);
public sealed record SpaceView(Guid Id, long Version, Guid BranchId, string Name, int Floor, decimal Area,
    IReadOnlyDictionary<Guid, CatalogEntryField> Fields, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public interface ISpaceStore
{
    Task<SpaceView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<SpaceView>> ListAsync(BranchSecurity permissions, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken);
    Task<bool> IsInUseAsync(Guid id, CancellationToken cancellationToken);
    Task<EntitySchema?> PublishedSchemaAsync(CancellationToken cancellationToken);
    Task<SpaceView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<SpaceView>> command, CancellationToken cancellationToken);
}

public sealed class Spaces(ISpaceStore store, IBranchStore branchStore, BranchDirectory branchAccess, IAggregateRepository<Branch> branches,
    IAggregateRepository<Space> repository, IAggregateRepository<EntitySchema> schemas, IUnitOfWork unitOfWork, ISpaceHistoryStore history,
    DirectoryCursor cursor, CalculationInvalidations invalidations)
{
    public Task<DirectoryPage<SpaceView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var now = branchAccess.ReadTime();
            var permissions = await branchAccess.AuthorizeAsync(false, cancellationToken);
            var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                directory = "spaces", actor = branchAccess.ActorId(), filters, permissions.Version
            })));
            var current = token is null ? null : cursor.Read(token, binding, now);
            var water = current?.HighWater ?? await store.HighWaterAsync(cancellationToken);
            var items = await store.ListAsync(permissions, filters, water, current?.After, now, cancellationToken);
            var next = items.Count > filters.Limit
                ? cursor.Write(water, new(items[filters.Limit - 1].CreatedAt, items[filters.Limit - 1].Id),
                    current?.ExpiresAt ?? now.AddDays(1), binding)
                : null;
            return new DirectoryPage<SpaceView>(items.Take(filters.Limit).ToArray(), next);
        }, cancellationToken);

    public Task<SpaceView> GetAsync(Guid id, CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var permissions = await branchAccess.AuthorizeAsync(false, cancellationToken);
            return await FindAsync(id, permissions, branchAccess.ReadTime(), cancellationToken);
        }, cancellationToken);

    public Task<SpaceView> CreateAsync(SpaceInput input, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("createSpace", null, input.BranchId, key, async (actor, time, permissions) =>
        {
            var branch = await branches.FindAsync(input.BranchId, cancellationToken) ?? throw NotFound();
            var period = new EffectivePeriod(branch.Parameters.Entries[0].Period.From, branch.Parameters.Entries[^1].Period.To);
            if (branch.Archived || period.To <= time)
                throw new AccessCommandException("invalidState", "The branch no longer operates.");
            var schema = await store.PublishedSchemaAsync(cancellationToken);
            var fields = await branchAccess.ExtensionValuesAsync(schema, input.Fields, null, permissions, cancellationToken);
            var space = new Space(Guid.NewGuid(), input.BranchId, input.Name, input.Floor, period, input.Area, schema?.Id, fields);
            repository.Add(space, new(actor, time, 1, "Space created"));
            history.StageInitial(space.Id, period, input.Area, time);
            return await CommitAsync(space.Id, permissions, time, cancellationToken);
        }, cancellationToken);

    public Task<SpaceView> UpdateAsync(Guid id, long version, SpaceInput input, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("updateSpace", id, null, key, async (actor, time, permissions) =>
        {
            var space = await LoadAsync(id, version, cancellationToken);
            if (space.BranchId != input.BranchId)
                throw new AccessCommandException("immutableField", "A space cannot move to another branch.");
            var branch = await branches.FindAsync(space.BranchId, cancellationToken) ?? throw NotFound();
            if (branch.Archived)
                throw new AccessCommandException("invalidState", "The branch is archived.");
            var start = time < space.Area.Entries[0].Period.From ? space.Area.Entries[0].Period.From : time;
            var current = space.Area.Entries.SingleOrDefault(x => x.Period.Contains(start));
            if (current is null) throw new AccessCommandException("invalidState", "The area has no active period.");
            var schema = space.SchemaId is { } schemaId ? await schemas.FindAsync(schemaId, cancellationToken) : null;
            var fields = await branchAccess.ExtensionValuesAsync(schema, input.Fields, space.Fields, permissions, cancellationToken);
            var period = new EffectivePeriod(start, current.Period.To);
            space.Update(input.Name, input.Floor, input.Area, period, fields, new(actor, time, version, "Space updated"));
            if (current.Value != input.Area)
            {
                await history.ReplaceAsync(id, period, input.Area, "Space area updated", time, cancellationToken);
                await invalidations.StageAreaAsync(space.BranchId, space.Id, period, time, cancellationToken);
            }
            return await CommitAsync(id, permissions, time, cancellationToken);
        }, cancellationToken);

    public Task<SpaceView> ArchiveAsync(Guid id, long version, string reason, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("archiveSpace", id, null, key, async (actor, time, permissions) =>
        {
            var space = await LoadAsync(id, version, cancellationToken);
            if (await store.IsInUseAsync(id, cancellationToken))
                throw new AccessCommandException("invalidState", "An active object still uses the space.");
            space.Retire(new(actor, time, version, reason), false);
            return await CommitAsync(id, permissions, time, cancellationToken);
        }, cancellationToken);

    public Task<DirectoryPage<SpaceHistoryView>> ListHistoryAsync(Guid id, DirectoryFilters filters, string? token,
        CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var now = branchAccess.ReadTime();
            var permissions = await branchAccess.AuthorizeAsync(false, cancellationToken);
            var space = await FindAsync(id, permissions, now, cancellationToken);
            var branch = await branchStore.FindAsync(space.BranchId, permissions, now, cancellationToken) ?? throw NotFound();
            var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                directory = "spaceHistory", space = id, actor = branchAccess.ActorId(), filters, permissions.Version, branch.RegionId
            })));
            var current = token is null ? null : cursor.Read(token, binding, now);
            if (filters.BranchId is { } b && b != branch.Id || filters.RegionId is { } r && r != branch.RegionId)
                return new DirectoryPage<SpaceHistoryView>([], null);
            var water = current?.HighWater ?? await history.HighWaterAsync(id, cancellationToken);
            var items = await history.ListAsync(id, filters, water, current?.After, cancellationToken);
            var next = items.Count > filters.Limit
                ? cursor.Write(water, new(items[filters.Limit - 1].CreatedAt, items[filters.Limit - 1].Id),
                    current?.ExpiresAt ?? now.AddDays(1), binding)
                : null;
            return new DirectoryPage<SpaceHistoryView>(items.Take(filters.Limit).ToArray(), next);
        }, cancellationToken);

    public Task<SpaceHistoryView> AddHistoryAsync(Guid id, long version, EffectivePeriod period, decimal area, string reason,
        AccessCommandKey key, CancellationToken cancellationToken)
    {
        var actor = branchAccess.ActorId();
        var now = branchAccess.ReadTime();
        return history.ExecuteAsync(actor, id, key, now, async () =>
        {
            var permissions = await branchAccess.AuthorizeAsync(true, cancellationToken, allowOperations: true);
            await FindAsync(id, permissions, now, cancellationToken);
        }, async () =>
        {
            var space = await LoadAsync(id, version, cancellationToken);
            var areaChanged = space.Area.Entries.Any(x => x.Value != area && x.Period.Overlaps(period));
            try { space.ChangeArea(period, area, new(actor, now, version, reason)); }
            catch (DomainException e) { throw new AccessCommandException("invalidBranchData", e.Message); }
            var result = await history.ReplaceAsync(id, period, area, reason.Trim(), now, cancellationToken);
            if (areaChanged)
                await invalidations.StageAreaAsync(space.BranchId, space.Id, period, now, cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);
            return result;
        }, cancellationToken);
    }

    private Task<SpaceView> ExecuteAsync(string operation, Guid? id, Guid? branchId, AccessCommandKey key,
        Func<Guid, DateTimeOffset, BranchSecurity, Task<SpaceView>> command, CancellationToken cancellationToken)
    {
        var actor = branchAccess.ActorId();
        var now = branchAccess.ReadTime();
        BranchSecurity? permissions = null;
        return store.ExecuteAsync(actor, operation, id, key, now, async () =>
        {
            permissions = await branchAccess.AuthorizeAsync(true, cancellationToken, allowOperations: true);
            if (id is { } target) await FindAsync(target, permissions, now, cancellationToken);
            else if (await branchStore.FindAsync(branchId!.Value, permissions, now, cancellationToken) is null) throw NotFound();
        }, () => command(actor, now, permissions!), cancellationToken);
    }

    private async Task<Space> LoadAsync(Guid id, long expected, CancellationToken cancellationToken)
    {
        var space = await repository.FindAsync(id, cancellationToken) ?? throw NotFound();
        if (space.Version != expected) throw new AccessCommandException("versionConflict", "Space version changed.", space.Version);
        if (space.Archived) throw new AccessCommandException("invalidState", "The space is archived.");
        return space;
    }

    private async Task<SpaceView> CommitAsync(Guid id, BranchSecurity permissions, DateTimeOffset time, CancellationToken cancellationToken)
    {
        await unitOfWork.CommitAsync(cancellationToken);
        return await FindAsync(id, permissions, time, cancellationToken);
    }

    private async Task<SpaceView> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset time, CancellationToken cancellationToken) =>
        await store.FindAsync(id, permissions, time, cancellationToken) ?? throw NotFound();

    private static AccessCommandException NotFound() => new("resourceNotFound", "Space or branch not found.");
}
