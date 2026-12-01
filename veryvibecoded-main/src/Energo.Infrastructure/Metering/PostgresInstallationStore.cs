using Energo.Application.Modules.Access;
using Energo.Application.Modules.Metering;
using Energo.Application.Modules.Registry;
using Energo.Domain.Modules.Metering;
using Energo.Infrastructure.Identity;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;
using static Energo.Infrastructure.Metering.PostgresMeteringPointStore;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Metering;

internal sealed class PostgresInstallationStore(EnergoDbContext db, AccessCommandTransaction commands) : IInstallationStore
{
    private static readonly string Projection = BranchAccess + "\n" + """
        SELECT i.* FROM metering.installation i
        JOIN metering.metering_point p ON p."Id" = i."PointId"
        JOIN metering.meter m ON m."Id" = i."MeterId"
        """;

    public async Task<InstallationView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + """ WHERE i."Id" = @id AND """ + AllRecipientsVisible;
        object[] parameters = [Parameter("id", NpgsqlDbType.Uuid, id), Parameter("now", NpgsqlDbType.TimestampTz, at),
            .. ScopeParameters(permissions)];
        var rows = await db.Set<InstallationRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return (await MapAsync(rows, at, cancellationToken)).SingleOrDefault();
    }

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM metering.installation")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<InstallationView>> ListAsync(BranchSecurity permissions, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + "\n" + """
            JOIN LATERAL (
                SELECT min(e."OccurredAt") AS created FROM exchange.audit_entry e
                WHERE e."EntityType" = 'Installation' AND e."EntityId" = i."Id"
            ) audit ON true
            WHERE
            """ + " " + AllRecipientsVisible + " AND " + RecipientFilter + """

              AND i."DirectorySequence" <= @high_water AND (@archived OR NOT i."Archived")
              AND (@search IS NULL OR strpos(lower(m."SerialNumber"), lower(@search)) > 0
                  OR strpos(lower(coalesce(p."Name", p."Id"::text)), lower(@search)) > 0)
            """ + Paging("""coalesce(audit.created, i."RecordedAt")""", "i.\"Id\"", filters.Sort);
        object[] parameters = [.. Parameters(filters, highWater, after, at), .. ScopeParameters(permissions)];
        var rows = await db.Set<InstallationRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return await MapAsync(rows, at, cancellationToken);
    }

    public Task<bool> UnitsCompatibleAsync(Guid resourceId, Guid[] unitIds, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<bool>($"""
            SELECT count(*) = cardinality({unitIds}) AS "Value"
            FROM customization.unit u CROSS JOIN customization.resource_definition r
            WHERE u."Id" = ANY({unitIds}) AND r."Id" = {resourceId}
              AND NOT u."Archived" AND NOT r."Archived" AND u."Dimension" = (r."BaseUnit"->>'Dimension')::int
            """).SingleAsync(cancellationToken);

    public Task<bool> RegisterIdsInUseAsync(Guid[] ids, CancellationToken cancellationToken) =>
        db.Set<InstalledRegisterRow>().AnyAsync(x => ids.Contains(x.Id), cancellationToken);

    public async Task<InstallationBoundary> BoundaryAsync(Guid installationId, DateTimeOffset end, CancellationToken cancellationToken)
    {
        var rows = await db.Set<ReadingRow>().FromSqlInterpolated($"""
            SELECT * FROM metering.reading r WHERE r."InstallationId" = {installationId} AND NOT r."Archived"
              AND (r."AcceptedAt" >= {end} OR EXISTS (
                  SELECT 1 FROM jsonb_array_elements(r."Revisions") revision
                  WHERE (revision->>'State')::int = {(int)ObservationState.Pending}
                    AND (revision->>'MeasuredAt')::timestamptz >= {end}
              ))
            """).AsNoTracking().ToListAsync(cancellationToken);
        var values = new Dictionary<Guid, decimal>();
        var laterOrPending = false;
        foreach (var row in rows)
        {
            var reading = StorageMapper.FromRow(row);
            if (reading.Active?.MeasuredAt > end || reading.Revisions.Any(x => x.State == ObservationState.Pending && x.MeasuredAt >= end))
                laterOrPending = true;
            if (reading.Active is { } active && active.MeasuredAt == end)
                values.Add(reading.RegisterId, active.Value);
        }
        return new(laterOrPending, values);
    }

    public async Task<InstallationView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<InstallationView>> command, CancellationToken cancellationToken)
    {
        try
        {
            return await commands.ExecuteAsync(actorId, operation, id, key, at, operation == "createInstallation" ? 201 : 200,
                authorize, async () =>
                {
                    if (operation == "replaceInstallation")
                        await db.Database.ExecuteSqlRawAsync(
                            "SET CONSTRAINTS metering.ex_installation_meter_period, metering.ex_installation_point_period DEFERRED", cancellationToken);
                    return await command();
                }, cancellationToken);
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.ExclusionViolation
            && e.ConstraintName is "ex_installation_meter_period" or "ex_installation_point_period")
        {
            throw new AccessCommandException("overlappingPeriod", "An installation overlaps an existing installation.");
        }
    }

    private async Task<InstallationView[]> MapAsync(IReadOnlyList<InstallationRow> rows, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        if (rows.Count == 0) return [];
        var ids = rows.Select(x => x.Id).ToArray();
        var timestamps = await db.Set<AuditEntryRow>().Where(x => x.EntityType == nameof(Installation) && ids.Contains(x.EntityId))
            .GroupBy(x => x.EntityId).Select(g => new { Id = g.Key, Created = g.Min(x => x.OccurredAt), Updated = g.Max(x => x.OccurredAt) })
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        return rows.Select(row =>
        {
            var installation = StorageMapper.FromRow(row);
            var time = timestamps.GetValueOrDefault(row.Id);
            var coefficient = installation.Coefficient.Entries.LastOrDefault(x => x.Period.From <= at)
                ?? installation.Coefficient.Entries[0];
            return new InstallationView(installation.Id, installation.Version, installation.PointId, installation.MeterId,
                installation.Period.From, installation.Period.To, coefficient.Value,
                installation.Registers.Select(x => new InstalledRegisterView(x.Id, x.Name!, x.Zone, x.UnitId!.Value, x.Modulus)).ToArray(),
                installation.InitialValues, time?.Created ?? row.RecordedAt, time?.Updated ?? row.RecordedAt, installation.Archived);
        }).ToArray();
    }
}
