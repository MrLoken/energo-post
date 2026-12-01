using Energo.Application.Modules.Access;
using Energo.Application.Modules.Customization;
using Energo.Application.Modules.Registry;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Registry;
using Energo.Infrastructure.Identity;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Registry;

internal sealed class PostgresSpaceStore(EnergoDbContext db, AccessCommandTransaction commands) : ISpaceStore
{
    private static readonly Guid ExtensionTypeId = Guid.Parse("a8599597-2716-508f-aaec-11fa4dcba383");
    private static readonly string Projection = "SELECT s.* " + From + """ JOIN registry.space s ON s."BranchId" = b."Id" """;

    public async Task<SpaceView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + """ WHERE s."Id" = @id AND """ + Visible;
        object[] parameters = [Parameter("id", NpgsqlDbType.Uuid, id), Parameter("now", NpgsqlDbType.TimestampTz, at),
            .. ScopeParameters(permissions)];
        var rows = await db.Set<SpaceRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return (await MapAsync(rows, at, cancellationToken)).SingleOrDefault();
    }

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM registry.space")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<SpaceView>> ListAsync(BranchSecurity permissions, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + """
            JOIN LATERAL (
                SELECT min(e."OccurredAt") AS created FROM exchange.audit_entry e
                WHERE e."EntityType" = 'Space' AND e."EntityId" = s."Id"
            ) audit ON true
            WHERE
            """ + Visible + """

              AND s."DirectorySequence" <= @high_water AND (@archived OR NOT s."Archived")
              AND (@branch IS NULL OR s."BranchId" = @branch)
              AND (@region IS NULL OR location.region = @region)
              AND (@search IS NULL OR strpos(lower(s."Name"), lower(@search)) > 0)
            """ + Paging("""coalesce(audit.created, s."RecordedAt")""", "s.\"Id\"", filters.Sort);
        object[] parameters = [.. Parameters(filters, highWater, after, at), .. ScopeParameters(permissions)];
        var rows = await db.Set<SpaceRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return await MapAsync(rows, at, cancellationToken);
    }

    public Task<bool> IsInUseAsync(Guid id, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM registry.equipment WHERE NOT "Archived" AND "SpaceId" = {id}
                UNION ALL
                SELECT 1 FROM calculation.allocation_rule a
                CROSS JOIN LATERAL jsonb_array_elements(a."Recipients") r
                WHERE a."Published" AND NOT a."Archived" AND (r->>'SpaceId')::uuid = {id}
            ) AS "Value"
            """).SingleAsync(cancellationToken);

    public async Task<EntitySchema?> PublishedSchemaAsync(CancellationToken cancellationToken)
    {
        var row = await db.Set<EntitySchemaRow>().AsNoTracking()
            .Where(x => x.TypeId == ExtensionTypeId && !x.Archived && x.State == (int)DefinitionState.Published)
            .OrderByDescending(x => x.SchemaVersion).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : StorageMapper.FromRow(row);
    }

    public Task<SpaceView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<SpaceView>> command, CancellationToken cancellationToken) =>
        commands.ExecuteAsync(actorId, operation, id, key, at, operation == "createSpace" ? 201 : 200,
            authorize, command, cancellationToken);

    private async Task<SpaceView[]> MapAsync(IReadOnlyList<SpaceRow> rows, DateTimeOffset at, CancellationToken cancellationToken)
    {
        if (rows.Count == 0) return [];
        var ids = rows.Select(x => x.Id).ToArray();
        var timestamps = await db.Set<AuditEntryRow>().Where(x => x.EntityType == nameof(Space) && ids.Contains(x.EntityId))
            .GroupBy(x => x.EntityId).Select(g => new { Id = g.Key, Created = g.Min(x => x.OccurredAt), Updated = g.Max(x => x.OccurredAt) })
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        return rows.Select(row =>
        {
            var space = StorageMapper.FromRow(row);
            var point = space.Area.Entries.LastOrDefault(x => x.Period.From <= at) ?? space.Area.Entries[0];
            var time = timestamps.GetValueOrDefault(row.Id);
            return new SpaceView(space.Id, space.Version, space.BranchId, space.Name, space.Floor, point.Value,
                space.Fields.ToDictionary(x => x.Key, x => CatalogEntryField.FromValue(x.Value)),
                time?.Created ?? row.RecordedAt, time?.Updated ?? row.RecordedAt, space.Archived);
        }).ToArray();
    }
}
