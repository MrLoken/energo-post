using System.Data;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Registry;
using Energo.Infrastructure.Identity;
using Energo.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;

namespace Energo.Infrastructure.Registry;

internal sealed class PostgresRegionStore(EnergoDbContext db, AccessCommandTransaction commands) : IRegionStore
{
    private const string Projection = """
        SELECT r."Id", r."Version", r."Code", r."Name", r."Archived",
            coalesce(a."CreatedAt", r."RecordedAt") AS "CreatedAt", coalesce(a."UpdatedAt", r."RecordedAt") AS "UpdatedAt"
        FROM registry.region r
        JOIN LATERAL (
            SELECT min(e."OccurredAt") AS "CreatedAt", max(e."OccurredAt") AS "UpdatedAt"
            FROM exchange.audit_entry e WHERE e."EntityType" = 'Region' AND e."EntityId" = r."Id"
        ) a ON true
        """;

    public async Task<T> ReadSnapshotAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var result = await read();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM registry.region")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<RegionView>> ListAsync(DirectoryFilters filters, bool network, Guid[] allowedRegions, long highWater,
        DirectoryPosition? after, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var sql = "WITH " + BranchLocations + "\n" + Projection + """

            WHERE r."DirectorySequence" <= @high_water AND (@network OR r."Id" = ANY(@allowed_regions))
              AND (@archived OR NOT r."Archived")
              AND (@search IS NULL OR strpos(lower(r."Code"), lower(@search)) > 0 OR strpos(lower(r."Name"), lower(@search)) > 0)
              AND (@region IS NULL OR r."Id" = @region)
              AND (@branch IS NULL OR EXISTS (SELECT 1 FROM branch_locations l WHERE l."Id" = @branch AND l.region = r."Id"))
            """ + Paging("""coalesce(a."CreatedAt", r."RecordedAt")""", "r.\"Id\"", filters.Sort);
        object[] parameters = [.. Parameters(filters, highWater, after, now),
            Parameter("network", NpgsqlDbType.Boolean, network),
            Parameter("allowed_regions", NpgsqlDbType.Array | NpgsqlDbType.Uuid, allowedRegions)];
        return await db.Database.SqlQueryRaw<RegionView>(sql, parameters).ToListAsync(cancellationToken);
    }

    public Task<RegionView?> FindViewAsync(Guid id, CancellationToken cancellationToken) =>
        db.Database.SqlQueryRaw<RegionView>(Projection + """ WHERE r."Id" = @id""", Parameter("id", NpgsqlDbType.Uuid, id))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<bool> HasActiveBranchesAsync(Guid id, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM registry.branch b
                CROSS JOIN LATERAL jsonb_array_elements(b."Parameters"->'Entries') e
                WHERE NOT b."Archived" AND (e->'Value'->>'RegionId')::uuid = {id}
                  AND ((e->'Period'->>'To') IS NULL OR {now} < (e->'Period'->>'To')::timestamptz)
            ) AS "Value"
            """).SingleAsync(cancellationToken);

    public async Task<RegionView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset now,
        Func<Task> authorize, Func<Task<RegionView>> command, CancellationToken cancellationToken)
    {
        try
        {
            return await commands.ExecuteAsync(actorId, operation, id, key, now, operation == "createRegion" ? 201 : 200,
                authorize, command, cancellationToken);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_region_Code" })
        {
            throw new AccessCommandException("invalidState", "The region code is already registered.");
        }
    }
}
