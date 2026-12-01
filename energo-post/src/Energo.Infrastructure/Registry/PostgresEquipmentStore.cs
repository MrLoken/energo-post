using Energo.Application.Modules.Access;
using Energo.Application.Modules.Customization;
using Energo.Application.Modules.Registry;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Registry;
using Energo.Domain.Modules.Maintenance;
using Energo.Infrastructure.Identity;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Registry;

internal sealed class PostgresEquipmentStore(EnergoDbContext db, AccessCommandTransaction commands) : IEquipmentStore
{
    private static readonly Guid ExtensionTypeId = Guid.Parse("df261f87-94bc-53e1-a3ad-c78b96fb92b2");
    private static readonly string Projection = "SELECT s.* " + From + """ JOIN registry.equipment s ON s."BranchId" = b."Id" """;

    public async Task<EquipmentView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + """ WHERE s."Id" = @id AND """ + Visible;
        object[] parameters = [Parameter("id", NpgsqlDbType.Uuid, id), Parameter("now", NpgsqlDbType.TimestampTz, at),
            .. ScopeParameters(permissions)];
        var rows = await db.Set<EquipmentRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return (await MapAsync(rows, at, cancellationToken)).SingleOrDefault();
    }

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM registry.equipment")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<EquipmentView>> ListAsync(BranchSecurity permissions, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + """
            JOIN LATERAL (
                SELECT min(e."OccurredAt") AS created FROM exchange.audit_entry e
                WHERE e."EntityType" = 'Equipment' AND e."EntityId" = s."Id"
            ) audit ON true
            WHERE
            """ + Visible + """

              AND s."DirectorySequence" <= @high_water AND (@archived OR NOT s."Archived")
              AND (@branch IS NULL OR s."BranchId" = @branch)
              AND (@region IS NULL OR location.region = @region)
              AND (@search IS NULL OR strpos(lower(s."Name"), lower(@search)) > 0)
            """ + Paging("""coalesce(audit.created, s."RecordedAt")""", "s.\"Id\"", filters.Sort);
        object[] parameters = [.. Parameters(filters, highWater, after, at), .. ScopeParameters(permissions)];
        var rows = await db.Set<EquipmentRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return await MapAsync(rows, at, cancellationToken);
    }

    public async Task<bool> LinksAvailableAsync(Guid branchId, Guid? spaceId, Guid typeId, CancellationToken cancellationToken)
    {
        if (spaceId is { } space && !await db.Set<SpaceRow>().AnyAsync(x => x.Id == space && x.BranchId == branchId && !x.Archived,
                cancellationToken))
            return false;

        return await (from item in db.Set<CatalogItemRow>()
                      join catalog in db.Set<CatalogDefinitionRow>() on item.CatalogId equals catalog.Id
                      where item.Id == typeId && !item.Archived && !catalog.Archived && catalog.Kind == (int)CatalogKind.EquipmentTypes
                      select item.Id).AnyAsync(cancellationToken);
    }

    public Task<bool> IsInUseAsync(Guid id, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM maintenance.maintenance_plan WHERE NOT "Archived" AND "EquipmentId" = {id}
                UNION ALL
                SELECT 1 FROM maintenance.work_order WHERE NOT "Archived" AND "EquipmentId" = {id}
                    AND "State" NOT IN ({(int)WorkState.Accepted}, {(int)WorkState.Cancelled})
            ) AS "Value"
            """).SingleAsync(cancellationToken);

    public async Task<EntitySchema?> PublishedSchemaAsync(CancellationToken cancellationToken)
    {
        var row = await db.Set<EntitySchemaRow>().AsNoTracking()
            .Where(x => x.TypeId == ExtensionTypeId && !x.Archived && x.State == (int)DefinitionState.Published)
            .OrderByDescending(x => x.SchemaVersion).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : StorageMapper.FromRow(row);
    }

    public Task<EquipmentView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<EquipmentView>> command, CancellationToken cancellationToken) =>
        commands.ExecuteAsync(actorId, operation, id, key, at, operation == "createEquipment" ? 201 : 200,
            authorize, command, cancellationToken);

    private async Task<EquipmentView[]> MapAsync(IReadOnlyList<EquipmentRow> rows, DateTimeOffset at, CancellationToken cancellationToken)
    {
        if (rows.Count == 0) return [];
        var ids = rows.Select(x => x.Id).ToArray();
        var timestamps = await db.Set<AuditEntryRow>().Where(x => x.EntityType == nameof(Equipment) && ids.Contains(x.EntityId))
            .GroupBy(x => x.EntityId).Select(g => new { Id = g.Key, Created = g.Min(x => x.OccurredAt), Updated = g.Max(x => x.OccurredAt) })
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        return rows.Select(row =>
        {
            var equipment = StorageMapper.FromRow(row);
            var time = timestamps.GetValueOrDefault(row.Id);
            return new EquipmentView(equipment.Id, equipment.Version, equipment.BranchId, equipment.SpaceId, equipment.TypeId,
                equipment.Name, equipment.SerialNumber, equipment.InstalledOn, equipment.FileIds.ToArray(),
                equipment.Fields.ToDictionary(x => x.Key, x => CatalogEntryField.FromValue(x.Value)),
                time?.Created ?? row.RecordedAt, time?.Updated ?? row.RecordedAt, equipment.Archived);
        }).ToArray();
    }
}
