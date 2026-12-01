using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Customization;
using Energo.Domain.Common;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Registry;

namespace Energo.Application.Modules.Registry;

public sealed record EquipmentInput(Guid BranchId, Guid? SpaceId, Guid TypeId, string Name, string? SerialNumber, DateOnly? InstalledOn,
    IReadOnlyDictionary<Guid, FieldValue> Fields, Guid[] FileIds);
public sealed record EquipmentView(Guid Id, long Version, Guid BranchId, Guid? SpaceId, Guid TypeId, string Name, string? SerialNumber,
    DateOnly? InstalledOn, Guid[] FileIds, IReadOnlyDictionary<Guid, CatalogEntryField> Fields, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public interface IEquipmentStore
{
    Task<EquipmentView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<EquipmentView>> ListAsync(BranchSecurity permissions, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken);
    Task<bool> LinksAvailableAsync(Guid branchId, Guid? spaceId, Guid typeId, CancellationToken cancellationToken);
    Task<bool> IsInUseAsync(Guid id, CancellationToken cancellationToken);
    Task<EntitySchema?> PublishedSchemaAsync(CancellationToken cancellationToken);
    Task<EquipmentView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<EquipmentView>> command, CancellationToken cancellationToken);
}

public sealed class EquipmentService(IEquipmentStore store, IBranchStore branchStore, BranchDirectory branchAccess, IAggregateRepository<Branch> branches,
    IAggregateRepository<Equipment> repository, IAggregateRepository<EntitySchema> schemas, IUnitOfWork unitOfWork, DirectoryCursor cursor)
{
    public Task<DirectoryPage<EquipmentView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var now = branchAccess.ReadTime();
            var permissions = await branchAccess.AuthorizeAsync(false, cancellationToken);
            var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                directory = "equipment", actor = branchAccess.ActorId(), filters, permissions.Version
            })));
            var current = token is null ? null : cursor.Read(token, binding, now);
            var water = current?.HighWater ?? await store.HighWaterAsync(cancellationToken);
            var items = await store.ListAsync(permissions, filters, water, current?.After, now, cancellationToken);
            var next = items.Count > filters.Limit
                ? cursor.Write(water, new(items[filters.Limit - 1].CreatedAt, items[filters.Limit - 1].Id),
                    current?.ExpiresAt ?? now.AddDays(1), binding)
                : null;
            return new DirectoryPage<EquipmentView>(items.Take(filters.Limit).ToArray(), next);
        }, cancellationToken);

    public Task<EquipmentView> GetAsync(Guid id, CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var permissions = await branchAccess.AuthorizeAsync(false, cancellationToken);
            return await FindAsync(id, permissions, branchAccess.ReadTime(), cancellationToken);
        }, cancellationToken);

    public Task<EquipmentView> CreateAsync(EquipmentInput input, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("createEquipment", null, input.BranchId, key, async (actor, time, permissions) =>
        {
            var branch = await branches.FindAsync(input.BranchId, cancellationToken) ?? throw NotFound();
            if (branch.Archived || branch.Parameters.Entries[^1].Period.To <= time)
                throw new AccessCommandException("invalidState", "The branch no longer operates.");
            await RequireLinksAsync(input, cancellationToken);
            var schema = await store.PublishedSchemaAsync(cancellationToken);
            var fields = await branchAccess.ExtensionValuesAsync(schema, input.Fields, null, permissions, cancellationToken);
            var equipment = new Equipment(Guid.NewGuid(), input.BranchId, input.SpaceId, input.TypeId, input.Name,
                input.SerialNumber, input.InstalledOn, schema?.Id, fields, input.FileIds);
            repository.Add(equipment, new(actor, time, 1, "Equipment created"));
            return await CommitAsync(equipment.Id, permissions, time, cancellationToken);
        }, cancellationToken);

    public Task<EquipmentView> UpdateAsync(Guid id, long version, EquipmentInput input, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("updateEquipment", id, null, key, async (actor, time, permissions) =>
        {
            var equipment = await LoadAsync(id, version, cancellationToken);
            if (equipment.BranchId != input.BranchId)
                throw new AccessCommandException("immutableField", "Equipment cannot move to another branch.");
            var branch = await branches.FindAsync(equipment.BranchId, cancellationToken) ?? throw NotFound();
            if (branch.Archived)
                throw new AccessCommandException("invalidState", "The branch is archived.");
            await RequireLinksAsync(input, cancellationToken);
            var schema = equipment.SchemaId is { } schemaId ? await schemas.FindAsync(schemaId, cancellationToken) : null;
            var fields = await branchAccess.ExtensionValuesAsync(schema, input.Fields, equipment.Fields, permissions, cancellationToken);
            equipment.Update(input.SpaceId, input.TypeId, input.Name, input.SerialNumber, input.InstalledOn, fields,
                input.FileIds, new(actor, time, version, "Equipment updated"));
            return await CommitAsync(id, permissions, time, cancellationToken);
        }, cancellationToken);

    public Task<EquipmentView> ArchiveAsync(Guid id, long version, string reason, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("archiveEquipment", id, null, key, async (actor, time, permissions) =>
        {
            var equipment = await LoadAsync(id, version, cancellationToken);
            if (await store.IsInUseAsync(id, cancellationToken))
                throw new AccessCommandException("invalidState", "An active work order or maintenance plan still uses the equipment.");
            equipment.Retire(new(actor, time, version, reason), false);
            return await CommitAsync(id, permissions, time, cancellationToken);
        }, cancellationToken);

    private Task<EquipmentView> ExecuteAsync(string operation, Guid? id, Guid? branchId, AccessCommandKey key,
        Func<Guid, DateTimeOffset, BranchSecurity, Task<EquipmentView>> command, CancellationToken cancellationToken)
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

    private async Task RequireLinksAsync(EquipmentInput input, CancellationToken cancellationToken)
    {
        if (!await store.LinksAvailableAsync(input.BranchId, input.SpaceId, input.TypeId, cancellationToken)
            || !await branchStore.AttachmentsAvailableAsync(input.FileIds, input.BranchId, cancellationToken))
            throw NotFound();
    }

    private async Task<Equipment> LoadAsync(Guid id, long expected, CancellationToken cancellationToken)
    {
        var equipment = await repository.FindAsync(id, cancellationToken) ?? throw NotFound();
        if (equipment.Version != expected) throw new AccessCommandException("versionConflict", "Equipment version changed.", equipment.Version);
        if (equipment.Archived) throw new AccessCommandException("invalidState", "The equipment is archived.");
        return equipment;
    }

    private async Task<EquipmentView> CommitAsync(Guid id, BranchSecurity permissions, DateTimeOffset time, CancellationToken cancellationToken)
    {
        await unitOfWork.CommitAsync(cancellationToken);
        return await FindAsync(id, permissions, time, cancellationToken);
    }

    private async Task<EquipmentView> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset time, CancellationToken cancellationToken) =>
        await store.FindAsync(id, permissions, time, cancellationToken) ?? throw NotFound();

    private static AccessCommandException NotFound() => new("resourceNotFound", "Equipment or a referenced object was not found.");
}
