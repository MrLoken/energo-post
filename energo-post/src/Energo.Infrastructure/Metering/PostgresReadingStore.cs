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

internal sealed class PostgresReadingStore(EnergoDbContext db, AccessCommandTransaction commands) : IReadingStore
{
    private static readonly string Projection = BranchAccess + "\n" + """
        SELECT v."Id", r."Id" AS "ReadingId", r."Version", r."InstallationId", r."RegisterId", r."Archived",
            (revision.data->>'MeasuredAt')::timestamptz AS "MeasuredAt",
            (revision.data->>'RegisteredAt')::timestamptz AS "CreatedAt",
            greatest(audit.updated, (revision.data->>'RegisteredAt')::timestamptz) AS "UpdatedAt",
            (revision.data->>'Value')::numeric AS "Value", (revision.data->>'State')::int AS "State",
            (revision.data->>'Source')::int AS "Source", revision.data->>'SourceReference' AS "SourceReference",
            (revision.data->>'AuthorId')::uuid AS "AuthorId", v."Number",
            CASE WHEN v."Number" > 1 THEN revision.data->>'Reason' END AS "Reason",
            previous."Id" AS "SupersedesId",
            ARRAY(SELECT f."Id" FROM jsonb_array_elements_text(
                    coalesce(nullif(revision.data->'FileIds', 'null'::jsonb), '[]'::jsonb)) WITH ORDINALITY file(id, position)
                JOIN exchange.stored_file f ON f."Id" = file.id::uuid
                JOIN branch_access a ON a."Id" = f."BranchId"
                WHERE NOT f."Archived" AND f."State" = @ready ORDER BY file.position) AS "FileIds"
        FROM metering.reading_revision v
        JOIN metering.reading r ON r."Id" = v."ReadingId"
        JOIN metering.installation i ON i."Id" = r."InstallationId"
        JOIN metering.metering_point p ON p."Id" = i."PointId"
        CROSS JOIN LATERAL (SELECT r."Revisions" -> (v."Number" - 1) AS data) revision
        LEFT JOIN metering.reading_revision previous ON previous."ReadingId" = r."Id"
            AND previous."Number" = (revision.data->>'Replaces')::int
        LEFT JOIN LATERAL (
            SELECT max(e."OccurredAt") AS updated FROM exchange.audit_entry e
            WHERE e."EntityType" = 'Reading' AND e."EntityId" = r."Id"
        ) audit ON true
        """;

    public async Task<ReadingView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken)
    {
        object[] arguments = [Parameter("id", NpgsqlDbType.Uuid, id), Parameter("now", NpgsqlDbType.TimestampTz, at),
            Parameter("ready", NpgsqlDbType.Integer, (int)FileState.Ready), .. ScopeParameters(permissions)];
        var sql = Projection + """ WHERE v."Id" = @id AND """ + AllRecipientsVisible;
        var rows = await db.Database.SqlQueryRaw<ReadingProjection>(sql, arguments).ToArrayAsync(cancellationToken);
        return (await MapAsync(rows, cancellationToken)).SingleOrDefault();
    }

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM metering.reading_revision")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<ReadingView>> ListAsync(ReadingFilters filters, BranchSecurity permissions, long water,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + " WHERE " + AllRecipientsVisible + " AND " + RecipientFilter + """

            AND v."DirectorySequence" <= @high_water AND (@archived OR NOT r."Archived")
            AND (@installation IS NULL OR r."InstallationId" = @installation)
            AND (@register IS NULL OR r."RegisterId" = @register)
            AND (@measured_from IS NULL OR (revision.data->>'MeasuredAt')::timestamptz >= @measured_from)
            AND (@measured_to IS NULL OR (revision.data->>'MeasuredAt')::timestamptz < @measured_to)
            AND (@state IS NULL OR (revision.data->>'State')::int = @state OR (@state = 0 AND (revision.data->>'State')::int = 1))
            AND (@search IS NULL OR strpos(lower(coalesce(revision.data->>'SourceReference','')), lower(@search)) > 0
                OR strpos(lower(coalesce(p."Name", p."Id"::text)), lower(@search)) > 0
                OR strpos(r."RegisterId"::text, lower(@search)) > 0)
            """ + Paging("(revision.data->>'RegisteredAt')::timestamptz", "v.\"Id\"", filters.Directory.Sort);
        object[] arguments = [.. Parameters(filters.Directory, water, after, at), .. ScopeParameters(permissions),
            Parameter("ready", NpgsqlDbType.Integer, (int)FileState.Ready),
            Parameter("installation", NpgsqlDbType.Uuid, filters.InstallationId), Parameter("register", NpgsqlDbType.Uuid, filters.RegisterId),
            Parameter("measured_from", NpgsqlDbType.TimestampTz, filters.From), Parameter("measured_to", NpgsqlDbType.TimestampTz, filters.To),
            Parameter("state", NpgsqlDbType.Integer, (int?)filters.State)];
        var rows = await db.Database.SqlQueryRaw<ReadingProjection>(sql, arguments).ToArrayAsync(cancellationToken);
        return await MapAsync(rows, cancellationToken);
    }

    public async Task<IReadOnlyList<ReadingSample>> NeighborsAsync(Guid registerId, Guid? excludedReading, DateTimeOffset measuredAt,
        CancellationToken cancellationToken, bool includeBoundaryInNext = false)
    {
        const string sql = """
            WITH observations AS NOT MATERIALIZED (
                SELECT "AcceptedAt" AS "At", "AcceptedValue" AS "Value" FROM metering.reading
                WHERE "RegisterId" = @register AND NOT "Archived" AND "Id" <> @excluded
            )
            (SELECT * FROM observations WHERE "At" < @measured OR ("At" = @measured AND NOT @next_includes_boundary)
             ORDER BY "At" DESC LIMIT 1)
            UNION ALL
            (SELECT * FROM observations WHERE "At" > @measured OR ("At" = @measured AND @next_includes_boundary)
             ORDER BY "At" LIMIT 1)
            """;
        return await db.Database.SqlQueryRaw<ReadingSample>(sql, Parameter("register", NpgsqlDbType.Uuid, registerId),
            Parameter("excluded", NpgsqlDbType.Uuid, excludedReading ?? Guid.Empty),
            Parameter("measured", NpgsqlDbType.TimestampTz, measuredAt),
            Parameter("next_includes_boundary", NpgsqlDbType.Boolean, includeBoundaryInNext)).ToArrayAsync(cancellationToken);
    }

    public Task<DateTimeOffset?> LatestAcceptedAtAsync(Guid installationId, CancellationToken cancellationToken) =>
        db.Set<ReadingRow>().Where(x => x.InstallationId == installationId && !x.Archived)
            .MaxAsync(x => x.AcceptedAt, cancellationToken);

    public void StageExternalIds(Guid readingId, ReadingExternalId[] externalIds) =>
        db.Set<ExternalIdentifierRow>().AddRange(externalIds.Select(x => new ExternalIdentifierRow
        {
            EntityId = readingId, EntityType = nameof(Reading), Source = x.Source, ExternalValue = x.Value
        }));

    public async Task<ReadingView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<ReadingView>> command, CancellationToken cancellationToken)
    {
        try
        {
            return await commands.ExecuteAsync(actorId, operation, id, key, at, operation == "createReading" ? 201 : 200,
                authorize, command, cancellationToken);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "PK_external_identifier" })
        {
            throw new AccessCommandException("duplicateObservation", "A reading already uses the external identifier.");
        }
    }

    private async Task<ReadingView[]> MapAsync(ReadingProjection[] rows, CancellationToken cancellationToken)
    {
        if (rows.Length == 0) return [];
        var ids = rows.Select(x => x.ReadingId).Distinct().ToArray();
        var aliases = await db.Set<ExternalIdentifierRow>().AsNoTracking()
            .Where(x => x.EntityType == nameof(Reading) && ids.Contains(x.EntityId)).OrderBy(x => x.Source).ThenBy(x => x.ExternalValue)
            .ToListAsync(cancellationToken);
        var byReading = aliases.ToLookup(x => x.EntityId, x => new ReadingExternalId(x.Source, x.ExternalValue));
        return rows.Select(x => new ReadingView(x.Id, x.ReadingId, x.Version, x.InstallationId, x.RegisterId, x.MeasuredAt,
            x.Value, Rules.EnumValue((ObservationSource)x.Source), x.SourceReference, x.FileIds,
            byReading[x.ReadingId].ToArray(), x.CreatedAt, x.UpdatedAt, x.Archived, Rules.EnumValue((ObservationState)x.State),
            x.Number, x.SupersedesId, x.Reason, x.AuthorId)).ToArray();
    }

    private sealed class ReadingProjection
    {
        public Guid Id { get; set; }
        public Guid ReadingId { get; set; }
        public long Version { get; set; }
        public Guid InstallationId { get; set; }
        public Guid RegisterId { get; set; }
        public DateTimeOffset MeasuredAt { get; set; }
        public decimal Value { get; set; }
        public int Source { get; set; }
        public string? SourceReference { get; set; }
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
