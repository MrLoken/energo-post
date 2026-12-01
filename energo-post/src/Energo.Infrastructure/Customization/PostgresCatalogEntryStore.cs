using System.Text.Json;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Customization;
using Energo.Domain.Modules.Customization;
using Energo.Infrastructure.Identity;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;

namespace Energo.Infrastructure.Customization;

internal sealed class PostgresCatalogEntryStore(EnergoDbContext db, AccessCommandTransaction commands) : ICatalogEntryStore
{
    private static readonly Guid ExtensionTypeId = Guid.Parse("f53170e0-7955-5189-8d7a-8327ec638d99");

    private const string Projection = """
        SELECT e."Id", e."Version", e."Code", e."DisplayName" AS "Name", e."Archived",
            e."Fields"::text AS "FieldsJson",
            coalesce(a."CreatedAt", e."RecordedAt") AS "CreatedAt",
            coalesce(a."UpdatedAt", e."RecordedAt") AS "UpdatedAt"
        FROM customization.catalog_item e
        JOIN LATERAL (
            SELECT min(m."OccurredAt") AS "CreatedAt", max(m."OccurredAt") AS "UpdatedAt"
            FROM exchange.audit_entry m WHERE m."EntityType" = 'CatalogItem' AND m."EntityId" = e."Id"
        ) a ON true
        """;

    public async Task<CatalogEntryView?> FindAsync(Guid catalogId, Guid id, CancellationToken cancellationToken)
    {
        var row = await db.Database.SqlQueryRaw<ReadRow>(Projection + """
             WHERE e."CatalogId" = @catalog AND e."Id" = @id
            """, Parameter("catalog", NpgsqlDbType.Uuid, catalogId), Parameter("id", NpgsqlDbType.Uuid, id))
            .SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : Map(row);
    }

    public Task<long> HighWaterAsync(Guid catalogId, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"""
            SELECT coalesce(max("DirectorySequence"), 0) AS "Value"
            FROM customization.catalog_item WHERE "CatalogId" = {catalogId}
            """).SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<CatalogEntryView>> ListAsync(Guid catalogId, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, CancellationToken cancellationToken)
    {
        var sql = Projection + """

            WHERE e."CatalogId" = @catalog AND e."DirectorySequence" <= @high_water
              AND (@archived OR NOT e."Archived")
              AND (@search IS NULL OR strpos(lower(e."Code"), lower(@search)) > 0
                   OR strpos(lower(e."DisplayName"), lower(@search)) > 0)
            """ + Paging("""coalesce(a."CreatedAt", e."RecordedAt")""", "e.\"Id\"", filters.Sort);
        object[] parameters = [.. Parameters(filters, highWater, after, default), Parameter("catalog", NpgsqlDbType.Uuid, catalogId)];
        var rows = await db.Database.SqlQueryRaw<ReadRow>(sql, parameters).ToListAsync(cancellationToken);
        return rows.Select(Map).ToArray();
    }

    public async Task<EntitySchema?> PublishedSchemaAsync(CancellationToken cancellationToken)
    {
        var row = await db.Set<EntitySchemaRow>().AsNoTracking()
            .Where(x => x.TypeId == ExtensionTypeId && !x.Archived && x.State == (int)DefinitionState.Published)
            .OrderByDescending(x => x.SchemaVersion).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : StorageMapper.FromRow(row);
    }

    public async Task<bool> ReferencesExistAsync(IReadOnlyDictionary<Guid, FieldValue> fields, CancellationToken cancellationToken)
    {
        var references = fields.Values.OfType<ReferenceValue>().ToArray();
        if (references.Length == 0) return true;

        var ids = references.Select(x => x.RecordId).Distinct().ToArray();
        var rows = await db.Set<CustomRecordRow>().AsNoTracking().Where(x => ids.Contains(x.Id) && !x.Archived)
            .Select(x => new { x.Id, x.TypeId }).ToListAsync(cancellationToken);
        var existing = rows.Select(x => (x.Id, x.TypeId)).ToHashSet();
        return references.All(x => existing.Contains((x.RecordId, x.TypeId)));
    }

    public Task<bool> IsInUseAsync(Guid id, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM registry.branch WHERE NOT "Archived" AND "TypeId" = {id}
                UNION ALL
                SELECT 1 FROM registry.equipment WHERE NOT "Archived" AND "TypeId" = {id}
                UNION ALL
                SELECT 1 FROM maintenance.work_order WHERE NOT "Archived" AND "WorkTypeId" = {id}
            ) AS "Value"
            """).SingleAsync(cancellationToken);

    public async Task<CatalogEntryView> ExecuteAsync(Guid actorId, string operation, Guid catalogId, Guid? entryId, AccessCommandKey key,
        DateTimeOffset now, Func<Task> authorize, Func<Task<CatalogEntryView>> command, CancellationToken cancellationToken)
    {
        var path = entryId is { } id ? $"{catalogId:D}/entries/{id:D}" : $"{catalogId:D}/entries";
        try
        {
            return await commands.ExecuteAsync(actorId, operation, entryId, key, now, operation == "createCatalogEntry" ? 201 : 200,
                authorize, command, cancellationToken, resourcePath: path);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_catalog_item_CatalogId_Code" })
        {
            throw new AccessCommandException("invalidState", "The entry code is already registered in this catalog.");
        }
    }

    private static CatalogEntryView Map(ReadRow row)
    {
        var fields = JsonSerializer.Deserialize<Dictionary<Guid, FieldValueData>>(row.FieldsJson)!;
        return new(row.Id, row.Version, row.Code, row.Name,
            fields.ToDictionary(x => x.Key, x => CatalogEntryField.FromValue(StorageMapper.FromData(x.Value))),
            row.CreatedAt, row.UpdatedAt, row.Archived);
    }

    private sealed record ReadRow(Guid Id, long Version, string Code, string Name, string FieldsJson,
        DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);
}
