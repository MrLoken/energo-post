using System.Text.Json;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Metering;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Exchange;
using Energo.Domain.Modules.Metering;
using Energo.Infrastructure.Identity;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;
using static Energo.Infrastructure.Metering.PostgresMeteringPointStore;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Metering;

internal sealed class PostgresPeriodVolumeStore(EnergoDbContext db, AccessCommandTransaction commands) : IPeriodVolumeStore
{
    private const string EntityType = "PeriodVolume";
    private static readonly string Projection = BranchAccess + "\n" + """
        SELECT v."Id", o."Id" AS "ObservationId", o."Version", p."Id" AS "PointId", o."Archived",
            coalesce((revision.data->>'UnitId')::uuid, o."UnitId") AS "UnitId",
            coalesce(revision.data->>'Zone','total') AS "Zone",
            (revision.data->'Period'->>'From')::timestamptz AS "From", (revision.data->'Period'->>'To')::timestamptz AS "To",
            (revision.data->>'RegisteredAt')::timestamptz AS "CreatedAt",
            greatest(audit.updated, (revision.data->>'RegisteredAt')::timestamptz) AS "UpdatedAt",
            (revision.data->>'Value')::numeric AS "Value", (revision.data->>'State')::int AS "State",
            coalesce((revision.data->>'Estimated')::boolean, (revision.data->>'State')::int = 1) AS "Estimated",
            (revision.data->>'Source')::int AS "Source", (revision.data->>'AuthorId')::uuid AS "AuthorId", v."Number",
            CASE WHEN v."Number" > 1 THEN revision.data->>'Reason' END AS "Reason",
            (revision.data->'ExternalIds')::text AS "ExternalIds", previous."Id" AS "SupersedesId",
            ARRAY(SELECT f."Id" FROM jsonb_array_elements_text(
                    coalesce(nullif(revision.data->'FileIds', 'null'::jsonb), '[]'::jsonb)) WITH ORDINALITY file(id, position)
                JOIN exchange.stored_file f ON f."Id" = file.id::uuid
                JOIN branch_access a ON a."Id" = f."BranchId"
                WHERE NOT f."Archived" AND f."State" = @ready ORDER BY file.position) AS "FileIds"
        FROM metering.period_volume_revision v
        JOIN metering.period_observation o ON o."Id" = v."ObservationId"
        JOIN metering.metering_point p ON p."Id" = o."OwnerId"
        CROSS JOIN LATERAL (SELECT o."Revisions" -> (v."Number" - 1) AS data) revision
        LEFT JOIN metering.period_volume_revision previous ON previous."ObservationId" = o."Id"
            AND previous."Number" = (revision.data->>'Replaces')::int
        LEFT JOIN LATERAL (
            SELECT max(e."OccurredAt") AS updated FROM exchange.audit_entry e
            WHERE e."EntityType" = 'PeriodObservation' AND e."EntityId" = o."Id"
        ) audit ON true
        """;

    public async Task<PeriodVolumeView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken)
    {
        object[] arguments = [Parameter("id", NpgsqlDbType.Uuid, id), Parameter("now", NpgsqlDbType.TimestampTz, at),
            Parameter("ready", NpgsqlDbType.Integer, (int)FileState.Ready), .. ScopeParameters(permissions)];
        var sql = Projection + """ WHERE v."Id" = @id AND """ + AllRecipientsVisible;
        var rows = await db.Database.SqlQueryRaw<VolumeProjection>(sql, arguments).ToArrayAsync(cancellationToken);
        return (await MapAsync(rows, cancellationToken)).SingleOrDefault();
    }

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM metering.period_volume_revision")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<PeriodVolumeView>> ListAsync(DirectoryFilters filters, BranchSecurity permissions, long water,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + " WHERE " + AllRecipientsVisible + " AND " + RecipientFilter + """

            AND v."DirectorySequence" <= @high_water AND (@archived OR NOT o."Archived")
            AND (@search IS NULL OR strpos(lower(coalesce(revision.data->>'Zone','total')), lower(@search)) > 0
                OR strpos(lower(coalesce(p."Name", p."Id"::text)), lower(@search)) > 0)
            """ + Paging("(revision.data->>'RegisteredAt')::timestamptz", "v.\"Id\"", filters.Sort);
        object[] arguments = [.. Parameters(filters, water, after, at), .. ScopeParameters(permissions),
            Parameter("ready", NpgsqlDbType.Integer, (int)FileState.Ready)];
        var rows = await db.Database.SqlQueryRaw<VolumeProjection>(sql, arguments).ToArrayAsync(cancellationToken);
        return await MapAsync(rows, cancellationToken);
    }

    public async Task ReserveExternalIdsAsync(Guid observationId, VolumeExternalId[] ids, CancellationToken cancellationToken)
    {
        if (ids.Length == 0) return;
        var sources = ids.Select(x => x.Source).Distinct().ToArray();
        var values = ids.Select(x => x.Value).Distinct().ToArray();
        var set = db.Set<ExternalIdentifierRow>();
        var existing = await set.AsNoTracking().Where(x => x.EntityType == EntityType && sources.Contains(x.Source)
            && values.Contains(x.ExternalValue)).ToDictionaryAsync(x => (x.Source, x.ExternalValue), x => x.EntityId, cancellationToken);
        foreach (var alias in ids)
        {
            if (existing.TryGetValue((alias.Source, alias.Value), out var owner))
            {
                if (owner != observationId) throw DuplicateAlias();
            }
            else
                set.Add(new ExternalIdentifierRow
                {
                    EntityId = observationId, EntityType = EntityType, Source = alias.Source, ExternalValue = alias.Value
                });
        }
    }

    public async Task<PeriodVolumeView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<PeriodVolumeView>> command, CancellationToken cancellationToken)
    {
        try
        {
            return await commands.ExecuteAsync(actorId, operation, id, key, at, operation == "createPeriodVolume" ? 201 : 200,
                authorize, command, cancellationToken);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "PK_external_identifier" })
        {
            throw DuplicateAlias();
        }
    }

    private async Task<PeriodVolumeView[]> MapAsync(VolumeProjection[] rows, CancellationToken cancellationToken)
    {
        var legacyIds = rows.Where(x => x.ExternalIds is null or "null").Select(x => x.ObservationId).Distinct().ToArray();
        var aliases = legacyIds.Length == 0 ? [] : await db.Set<ExternalIdentifierRow>().AsNoTracking()
            .Where(x => x.EntityType == EntityType && legacyIds.Contains(x.EntityId)).OrderBy(x => x.Source).ThenBy(x => x.ExternalValue)
            .ToListAsync(cancellationToken);
        var byVolume = aliases.ToLookup(x => x.EntityId, x => new VolumeExternalId(x.Source, x.ExternalValue));
        return rows.Select(x => new PeriodVolumeView(x.Id, x.ObservationId, x.Version, x.PointId, x.UnitId, x.Zone,
            x.From, x.To, x.Value, Rules.EnumValue((ObservationSource)x.Source), x.Estimated, x.FileIds,
            (x.ExternalIds is null ? null : JsonSerializer.Deserialize<VolumeExternalId[]>(x.ExternalIds)) ?? byVolume[x.ObservationId].ToArray(),
            x.CreatedAt, x.UpdatedAt, x.Archived, Rules.EnumValue((ObservationState)x.State),
            x.Number, x.SupersedesId, x.Reason, x.AuthorId)).ToArray();
    }

    private static AccessCommandException DuplicateAlias() => new("duplicateObservation", "A direct volume already uses the external identifier.");

    private sealed class VolumeProjection
    {
        public Guid Id { get; set; }
        public Guid ObservationId { get; set; }
        public long Version { get; set; }
        public Guid PointId { get; set; }
        public Guid UnitId { get; set; }
        public string Zone { get; set; } = string.Empty;
        public DateTimeOffset From { get; set; }
        public DateTimeOffset To { get; set; }
        public decimal Value { get; set; }
        public int Source { get; set; }
        public bool Estimated { get; set; }
        public string? ExternalIds { get; set; }
        public Guid[] FileIds { get; set; } = [];
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset UpdatedAt { get; set; }
        public bool Archived { get; set; }
        public int State { get; set; }
        public int Number { get; set; }
        public Guid? SupersedesId { get; set; }
        public string? Reason { get; set; }
        public Guid AuthorId { get; set; }
    }
}
