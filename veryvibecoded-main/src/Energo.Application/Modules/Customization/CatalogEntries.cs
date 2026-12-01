using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Domain.Common;
using Energo.Domain.Modules.Customization;

namespace Energo.Application.Modules.Customization;

public sealed record CatalogEntryField(string Kind, string? Text = null, decimal? Number = null, DateOnly? Date = null,
    bool? Boolean = null, Guid? TypeId = null, Guid? RecordId = null)
{
    public static CatalogEntryField FromValue(FieldValue value) => value switch
    {
        TextValue x => new("text", Text: x.Value),
        NumberValue x => new("number", Number: x.Value),
        DateValue x => new("date", Date: x.Value),
        BooleanValue x => new("boolean", Boolean: x.Value),
        ReferenceValue x => new("reference", TypeId: x.TypeId, RecordId: x.RecordId),
        NullValue => new("null"),
        _ => throw new InvalidOperationException("Unknown field value.")
    };
}

public sealed record CatalogEntryView(Guid Id, long Version, string Code, string Name,
    IReadOnlyDictionary<Guid, CatalogEntryField> Fields, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public interface ICatalogEntryStore
{
    Task<CatalogEntryView?> FindAsync(Guid catalogId, Guid id, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(Guid catalogId, CancellationToken cancellationToken);
    Task<IReadOnlyList<CatalogEntryView>> ListAsync(Guid catalogId, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, CancellationToken cancellationToken);
    Task<EntitySchema?> PublishedSchemaAsync(CancellationToken cancellationToken);
    Task<bool> ReferencesExistAsync(IReadOnlyDictionary<Guid, FieldValue> fields, CancellationToken cancellationToken);
    Task<bool> IsInUseAsync(Guid id, CancellationToken cancellationToken);
    Task<CatalogEntryView> ExecuteAsync(Guid actorId, string operation, Guid catalogId, Guid? entryId, AccessCommandKey key,
        DateTimeOffset now, Func<Task> authorize, Func<Task<CatalogEntryView>> command, CancellationToken cancellationToken);
}

public sealed class CatalogEntries(ICatalogEntryStore store, ICatalogStore catalogs, CustomizationAccess access,
    IAggregateRepository<CatalogDefinition> catalogRepository, IAggregateRepository<CatalogItem> entries,
    IAggregateRepository<EntitySchema> schemas, IUnitOfWork unitOfWork)
{
    public Task<CatalogEntryView> GetAsync(Guid catalogId, Guid id, CancellationToken cancellationToken) =>
        catalogs.ReadSnapshotAsync(async () =>
        {
            await access.AuthorizeAsync(false, cancellationToken);
            return await FindAsync(catalogId, id, cancellationToken);
        }, cancellationToken);

    public Task<DirectoryPage<CatalogEntryView>> ListAsync(Guid catalogId, DirectoryFilters filters, string? cursor,
        CancellationToken cancellationToken) =>
        catalogs.ReadSnapshotAsync(async () =>
        {
            await access.AuthorizeAsync(false, cancellationToken);
            if (await catalogs.FindAsync(catalogId, cancellationToken) is null) throw NotFound();
            return await access.ListAsync($"catalog:{catalogId:D}", filters, cursor,
                () => store.HighWaterAsync(catalogId, cancellationToken),
                (water, after) => store.ListAsync(catalogId, filters, water, after, cancellationToken),
                item => new(item.CreatedAt, item.Id), cancellationToken);
        }, cancellationToken);

    public Task<CatalogEntryView> CreateAsync(Guid catalogId, long expected, string code, string name,
        IReadOnlyDictionary<Guid, FieldValue> fields, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("createCatalogEntry", catalogId, null, key, async (id, at) =>
        {
            var catalog = await catalogRepository.FindAsync(catalogId, cancellationToken) ?? throw NotFound();
            EnsureVersion(catalog, expected);
            var schema = await store.PublishedSchemaAsync(cancellationToken);
            var item = Validate(() => new CatalogItem(Guid.NewGuid(), catalogId, code, name, schema, fields));
            await RequireReferencesAsync(item.Fields, cancellationToken);
            catalog.AddEntry(new(id, at, expected, "Catalog entry added"));
            entries.Add(item, new(id, at, 1, "Catalog entry created"));
            return await CommitAsync(catalogId, item.Id, cancellationToken);
        }, cancellationToken);

    public Task<CatalogEntryView> UpdateAsync(Guid catalogId, Guid entryId, long expected, string code, string name,
        IReadOnlyDictionary<Guid, FieldValue> fields, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("updateCatalogEntry", catalogId, entryId, key, async (id, at) =>
        {
            var item = await LoadAsync(catalogId, entryId, expected, cancellationToken);
            if (item.Code != code.Trim())
                throw new AccessCommandException("immutableField", "The catalog entry code cannot be changed.");
            var schema = item.SchemaId is { } schemaId
                ? await schemas.FindAsync(schemaId, cancellationToken) : null;
            Validate(() => { item.Update(name, schema, fields, new(id, at, expected, "Catalog entry updated")); return item; });
            await RequireReferencesAsync(item.Fields, cancellationToken);
            return await CommitAsync(catalogId, item.Id, cancellationToken);
        }, cancellationToken);

    public Task<CatalogEntryView> ArchiveAsync(Guid catalogId, Guid entryId, long expected, string reason,
        AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("archiveCatalogEntry", catalogId, entryId, key, async (id, at) =>
        {
            var item = await LoadAsync(catalogId, entryId, expected, cancellationToken);
            if (await store.IsInUseAsync(entryId, cancellationToken))
                throw new AccessCommandException("invalidState", "An active record still uses this catalog entry.");
            item.Retire(new(id, at, expected, reason));
            return await CommitAsync(catalogId, item.Id, cancellationToken);
        }, cancellationToken);

    private Task<CatalogEntryView> ExecuteAsync(string operation, Guid catalogId, Guid? entryId, AccessCommandKey key,
        Func<Guid, DateTimeOffset, Task<CatalogEntryView>> command, CancellationToken cancellationToken)
    {
        var actor = access.ActorId();
        var now = access.ReadTime();
        return store.ExecuteAsync(actor, operation, catalogId, entryId, key, now,
            async () =>
            {
                await access.AuthorizeAsync(true, cancellationToken);
                if (await catalogs.FindAsync(catalogId, cancellationToken) is null) throw NotFound();
                if (entryId is { } target) await FindAsync(catalogId, target, cancellationToken);
            }, () => command(actor, now), cancellationToken);
    }

    private async Task<CatalogItem> LoadAsync(Guid catalogId, Guid id, long expected, CancellationToken cancellationToken)
    {
        var item = await entries.FindAsync(id, cancellationToken);
        if (item is null || item.CatalogId != catalogId) throw NotFound();
        EnsureVersion(item, expected);
        return item;
    }

    private static void EnsureVersion(AggregateRoot target, long expected)
    {
        if (target.Version != expected)
            throw new AccessCommandException("versionConflict", "The resource version changed.", target.Version);
        if (target.Archived)
            throw new AccessCommandException("invalidState", "The resource is archived.");
    }

    private async Task<CatalogEntryView> CommitAsync(Guid catalogId, Guid id, CancellationToken cancellationToken)
    {
        await unitOfWork.CommitAsync(cancellationToken);
        return await FindAsync(catalogId, id, cancellationToken);
    }

    private async Task<CatalogEntryView> FindAsync(Guid catalogId, Guid id, CancellationToken cancellationToken) =>
        await store.FindAsync(catalogId, id, cancellationToken) ?? throw NotFound();

    private async Task RequireReferencesAsync(IReadOnlyDictionary<Guid, FieldValue> values, CancellationToken cancellationToken)
    {
        if (!await store.ReferencesExistAsync(values, cancellationToken))
            throw new AccessCommandException("invalidFieldValue", "An extension field references an unavailable record.");
    }

    private static T Validate<T>(Func<T> command)
    {
        try { return command(); }
        catch (DomainException e)
        {
            throw new AccessCommandException("invalidFieldValue", e.Message);
        }
    }

    private static AccessCommandException NotFound() => new("resourceNotFound", "Catalog or catalog entry not found.");
}
