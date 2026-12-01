using Energo.Application.Modules.Access;
using Energo.Application.Modules.Customization;
using Energo.Application.Modules.Metering;
using Energo.Application.Modules.Registry;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Exchange;
using Energo.Domain.Modules.Metering;
using Energo.Infrastructure.Identity;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Metering;

internal sealed class PostgresMeteringPointStore(EnergoDbContext db, AccessCommandTransaction commands) : IMeteringPointStore
{
    private static readonly Guid ExtensionTypeId = Guid.Parse("daefb829-f34e-5ea2-9811-69371bb6686d");
    internal static readonly string BranchAccess = """
        WITH branch_access AS (SELECT b."Id", location.region
        """ + "\n" + From + " WHERE " + Visible + """
        )
        """;

    internal const string AllRecipientsVisible = """
        jsonb_array_length(p."BranchIds") > 0 AND NOT EXISTS (
            SELECT 1 FROM jsonb_array_elements_text(p."BranchIds") recipient(id)
            WHERE NOT EXISTS (SELECT 1 FROM branch_access a WHERE a."Id" = recipient.id::uuid)
        )
        """;

    internal const string RecipientFilter = """
        EXISTS (SELECT 1 FROM branch_access a
            WHERE p."BranchIds" ? a."Id"::text AND (@branch IS NULL OR a."Id" = @branch)
                AND (@region IS NULL OR a.region = @region))
        """;

    private static readonly string Projection = BranchAccess + "\nSELECT p.* FROM metering.metering_point p";

    public async Task<MeteringPointView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + """ WHERE p."Id" = @id AND """ + AllRecipientsVisible;
        object[] parameters = [Parameter("id", NpgsqlDbType.Uuid, id), Parameter("now", NpgsqlDbType.TimestampTz, at),
            .. ScopeParameters(permissions)];
        var rows = await db.Set<MeteringPointRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return (await MapAsync(rows, at, cancellationToken)).SingleOrDefault();
    }

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM metering.metering_point")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<MeteringPointView>> ListAsync(BranchSecurity permissions, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + "\n" + """
            JOIN LATERAL (
                SELECT min(e."OccurredAt") AS created FROM exchange.audit_entry e
                WHERE e."EntityType" = 'MeteringPoint' AND e."EntityId" = p."Id"
            ) audit ON true
            WHERE
            """ + " " + AllRecipientsVisible + " AND " + RecipientFilter + """

              AND p."DirectorySequence" <= @high_water AND (@archived OR NOT p."Archived")
              AND (@search IS NULL OR strpos(lower(coalesce(p."Name", p."Id"::text)), lower(@search)) > 0)
            """ + Paging("""coalesce(audit.created, p."RecordedAt")""", "p.\"Id\"", filters.Sort);
        object[] parameters = [.. Parameters(filters, highWater, after, at), .. ScopeParameters(permissions)];
        var rows = await db.Set<MeteringPointRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return await MapAsync(rows, at, cancellationToken);
    }

    public Task<bool> FilesAvailableAsync(Guid pointId, Guid[] files, CancellationToken cancellationToken) =>
        files.Length == 0 ? Task.FromResult(true) : db.Database.SqlQuery<bool>($"""
            SELECT count(*) = cardinality({files}) AS "Value"
            FROM exchange.stored_file f JOIN metering.metering_point p ON p."Id" = {pointId}
            WHERE f."Id" = ANY({files}) AND NOT f."Archived" AND f."State" = {(int)FileState.Ready}
                AND p."BranchIds" ? f."BranchId"::text
            """).SingleAsync(cancellationToken);

    public Task<bool> LinksAvailableAsync(Guid resourceId, Guid unitId, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM customization.unit u CROSS JOIN customization.resource_definition r
                WHERE u."Id" = {unitId} AND r."Id" = {resourceId}
                  AND NOT u."Archived" AND NOT r."Archived" AND u."Dimension" = (r."BaseUnit"->>'Dimension')::int
            ) AS "Value"
            """).SingleAsync(cancellationToken);

    public Task<bool> IsInUseAsync(Guid id, DateTimeOffset at, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM metering.metering_point WHERE NOT "Archived" AND "ParentId" = {id}
                UNION ALL
                SELECT 1 FROM metering.installation WHERE NOT "Archived" AND "PointId" = {id}
                    AND ("EffectiveTo" IS NULL OR "EffectiveTo" > {at})
                UNION ALL
                SELECT 1 FROM calculation.allocation_rule WHERE NOT "Archived" AND "PointId" = {id}
                    AND ("EffectiveTo" IS NULL OR "EffectiveTo" > {at})
                UNION ALL
                SELECT 1 FROM calculation.tariff_assignment WHERE NOT "Archived" AND "PointId" = {id}
                    AND ("EffectiveTo" IS NULL OR "EffectiveTo" > {at})
            ) AS "Value"
            """).SingleAsync(cancellationToken);

    public async Task<EntitySchema?> PublishedSchemaAsync(CancellationToken cancellationToken)
    {
        var row = await db.Set<EntitySchemaRow>().AsNoTracking()
            .Where(x => x.TypeId == ExtensionTypeId && !x.Archived && x.State == (int)DefinitionState.Published)
            .OrderByDescending(x => x.SchemaVersion).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : StorageMapper.FromRow(row);
    }

    public Task<MeteringPointView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<MeteringPointView>> command, CancellationToken cancellationToken) =>
        commands.ExecuteAsync(actorId, operation, id, key, at, operation == "createMeteringPoint" ? 201 : 200,
            authorize, command, cancellationToken);

    private async Task<MeteringPointView[]> MapAsync(IReadOnlyList<MeteringPointRow> rows, DateTimeOffset at, CancellationToken cancellationToken)
    {
        if (rows.Count == 0) return [];
        var ids = rows.Select(x => x.Id).ToArray();
        var timestamps = await db.Set<AuditEntryRow>().Where(x => x.EntityType == nameof(MeteringPoint) && ids.Contains(x.EntityId))
            .GroupBy(x => x.EntityId).Select(g => new { Id = g.Key, Created = g.Min(x => x.OccurredAt), Updated = g.Max(x => x.OccurredAt) })
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var legacyResources = rows.Where(x => x.UnitId is null).Select(x => x.ResourceId).Distinct().ToArray();
        var baseUnits = await db.Set<ResourceDefinitionRow>().AsNoTracking().Where(x => legacyResources.Contains(x.Id))
            .Select(x => new { x.Id, x.BaseUnit }).ToDictionaryAsync(x => x.Id, x => x.BaseUnit.Id, cancellationToken);
        return rows.Select(row =>
        {
            var point = StorageMapper.FromRow(row);
            var source = point.Source.Entries.LastOrDefault(entry => entry.Period.From <= at) ?? point.Source.Entries[0];
            var time = timestamps.GetValueOrDefault(point.Id);
            return new MeteringPointView(point.Id, point.Version, point.Name ?? point.Id.ToString("D"), point.ResourceId,
                point.UnitId ?? baseUnits[point.ResourceId], point.BranchIds.ToArray(), point.ParentId, point.Purpose, source.Value,
                point.Fields.ToDictionary(x => x.Key, x => CatalogEntryField.FromValue(x.Value)),
                time?.Created ?? row.RecordedAt, time?.Updated ?? row.RecordedAt, point.Archived);
        }).ToArray();
    }
}
