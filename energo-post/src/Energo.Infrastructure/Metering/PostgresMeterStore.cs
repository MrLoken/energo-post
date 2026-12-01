using Energo.Application.Modules.Access;
using Energo.Application.Modules.Metering;
using Energo.Application.Modules.Registry;
using Energo.Domain.Modules.Exchange;
using Energo.Domain.Modules.Metering;
using Energo.Infrastructure.Identity;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;
using static Energo.Infrastructure.Metering.PostgresMeteringPointStore;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Metering;

internal sealed class PostgresMeterStore(EnergoDbContext db, AccessCommandTransaction commands) : IMeterStore
{
    private const string InstallationScope = """
        LEFT JOIN LATERAL (
            SELECT point."BranchIds" FROM metering.installation i
            JOIN metering.metering_point point ON point."Id" = i."PointId"
            WHERE i."MeterId" = m."Id" AND NOT i."Archived" AND i."EffectiveFrom" <= @now
            ORDER BY i."EffectiveFrom" DESC, i."Id"
            LIMIT 1
        ) p ON true
        """;

    private static readonly string Projection = BranchAccess + "\nSELECT m.* FROM metering.meter m\n" + InstallationScope;
    private static readonly string MeterVisible = "(p.\"BranchIds\" IS NULL AND @network OR " + AllRecipientsVisible + ")";
    private static readonly string MeterRecipientFilter = "((@branch IS NULL AND @region IS NULL) OR " + RecipientFilter + ")";

    public async Task<MeterView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + """ WHERE m."Id" = @id AND """ + MeterVisible;
        object[] parameters = [Parameter("id", NpgsqlDbType.Uuid, id), Parameter("now", NpgsqlDbType.TimestampTz, at),
            .. ScopeParameters(permissions)];
        var rows = await db.Set<MeterRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return (await MapAsync(rows, permissions, at, cancellationToken)).SingleOrDefault();
    }

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM metering.meter")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<MeterView>> ListAsync(BranchSecurity permissions, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + "\n" + """
            JOIN LATERAL (
                SELECT min(e."OccurredAt") AS created FROM exchange.audit_entry e
                WHERE e."EntityType" = 'Meter' AND e."EntityId" = m."Id"
            ) audit ON true
            WHERE
            """ + " " + MeterVisible + " AND " + MeterRecipientFilter + """

              AND m."DirectorySequence" <= @high_water AND (@archived OR NOT m."Archived")
              AND (@search IS NULL OR strpos(lower(m."SerialNumber"), lower(@search)) > 0
                  OR strpos(lower(m."Manufacturer"), lower(@search)) > 0 OR strpos(lower(m."Model"), lower(@search)) > 0)
            """ + Paging("""coalesce(audit.created, m."RecordedAt")""", "m.\"Id\"", filters.Sort);
        object[] parameters = [.. Parameters(filters, highWater, after, at), .. ScopeParameters(permissions)];
        var rows = await db.Set<MeterRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return await MapAsync(rows, permissions, at, cancellationToken);
    }

    public Task<bool> ActiveResourceAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<ResourceDefinitionRow>().AnyAsync(x => x.Id == id && !x.Archived, cancellationToken);

    public Task<bool> HasInstallationAsync(Guid id, DateTimeOffset at, CancellationToken cancellationToken) =>
        db.Set<InstallationRow>().AnyAsync(x => x.MeterId == id && !x.Archived
            && (x.EffectiveTo == null || x.EffectiveTo > at), cancellationToken);

    public Task<bool> AttachmentsAvailableAsync(Guid[] ids, Guid? meterId, BranchSecurity permissions, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        if (ids.Length == 0) return Task.FromResult(true);
        var sql = BranchAccess + "\n" + """
            SELECT count(*) = cardinality(@files) AS "Value"
            FROM exchange.stored_file f
            JOIN branch_access a ON a."Id" = f."BranchId"
            LEFT JOIN metering.meter m ON m."Id" = @meter_id
            """ + "\n" + InstallationScope + "\n" + """
            WHERE f."Id" = ANY(@files) AND NOT f."Archived" AND f."State" = @ready
              AND (p."BranchIds" IS NULL OR p."BranchIds" ? f."BranchId"::text)
            """;
        object[] parameters = [Parameter("meter_id", NpgsqlDbType.Uuid, meterId),
            Parameter("files", NpgsqlDbType.Array | NpgsqlDbType.Uuid, ids), Parameter("ready", NpgsqlDbType.Integer, (int)FileState.Ready),
            Parameter("now", NpgsqlDbType.TimestampTz, at), .. ScopeParameters(permissions)];
        return db.Database.SqlQueryRaw<bool>(sql, parameters).SingleAsync(cancellationToken);
    }

    public Task<bool> MatchesRecipientAsync(Guid id, BranchSecurity permissions, DirectoryFilters filters, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        var sql = BranchAccess + "\nSELECT EXISTS (SELECT 1 FROM metering.meter m\n" + InstallationScope
            + """ WHERE m."Id" = @id AND """ + MeterVisible + " AND " + MeterRecipientFilter + """) AS "Value" """;
        object[] parameters = [Parameter("id", NpgsqlDbType.Uuid, id),
            Parameter("branch", NpgsqlDbType.Uuid, filters.BranchId), Parameter("region", NpgsqlDbType.Uuid, filters.RegionId),
            Parameter("now", NpgsqlDbType.TimestampTz, at), .. ScopeParameters(permissions)];
        return db.Database.SqlQueryRaw<bool>(sql, parameters).SingleAsync(cancellationToken);
    }

    public Task<MeterView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<MeterView>> command, CancellationToken cancellationToken) =>
        commands.ExecuteAsync(actorId, operation, id, key, at, operation == "createMeter" ? 201 : 200,
            authorize, command, cancellationToken);

    private async Task<MeterView[]> MapAsync(IReadOnlyList<MeterRow> rows, BranchSecurity permissions, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        if (rows.Count == 0) return [];
        var ids = rows.Select(x => x.Id).ToArray();
        var timestamps = await db.Set<AuditEntryRow>().Where(x => x.EntityType == nameof(Meter) && ids.Contains(x.EntityId))
            .GroupBy(x => x.EntityId).Select(g => new { Id = g.Key, Created = g.Min(x => x.OccurredAt), Updated = g.Max(x => x.OccurredAt) })
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var files = rows.SelectMany(x => x.FileIds).Distinct().ToArray();
        var accessibleFiles = new HashSet<Guid>();
        if (files.Length > 0)
        {
            var sql = BranchAccess + "\n" + """
                SELECT f."Id" AS "Value" FROM exchange.stored_file f
                JOIN branch_access a ON a."Id" = f."BranchId"
                WHERE f."Id" = ANY(@files) AND NOT f."Archived" AND f."State" = @ready
                """;
            object[] parameters = [Parameter("files", NpgsqlDbType.Array | NpgsqlDbType.Uuid, files),
                Parameter("ready", NpgsqlDbType.Integer, (int)FileState.Ready),
                Parameter("now", NpgsqlDbType.TimestampTz, at), .. ScopeParameters(permissions)];
            accessibleFiles.UnionWith(await db.Database.SqlQueryRaw<Guid>(sql, parameters).ToListAsync(cancellationToken));
        }

        return rows.Select(row =>
        {
            var meter = StorageMapper.FromRow(row);
            var time = timestamps.GetValueOrDefault(row.Id);
            return new MeterView(meter.Id, meter.Version, meter.SerialNumber, meter.Manufacturer ?? meter.SerialNumber,
                meter.Model ?? meter.SerialNumber, meter.ResourceId, meter.VerificationDueOn, meter.FileIds.Where(accessibleFiles.Contains).ToArray(),
                time?.Created ?? row.RecordedAt, time?.Updated ?? row.RecordedAt, meter.Archived);
        }).ToArray();
    }
}
