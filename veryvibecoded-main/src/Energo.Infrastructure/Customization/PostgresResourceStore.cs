using System.Data;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Customization;
using Energo.Infrastructure.Identity;
using Energo.Domain.Modules.Calculation;
using Energo.Persistence.Models;
using Energo.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;

namespace Energo.Infrastructure.Customization;

internal sealed class PostgresResourceStore(EnergoDbContext db, AccessCommandTransaction commands) : IResourceStore
{
    private const string Projection = """
        SELECT c."Id", c."Version", c."Code", c."DisplayName" AS "Name", (c."BaseUnit"->>'Dimension')::int AS "Dimension", (c."BaseUnit"->>'Id')::uuid AS "BaseUnitId", c."Archived",
            coalesce(a."CreatedAt", c."RecordedAt") AS "CreatedAt", coalesce(a."UpdatedAt", c."RecordedAt") AS "UpdatedAt"
        FROM customization.resource_definition c
        JOIN LATERAL (
            SELECT min(e."OccurredAt") AS "CreatedAt", max(e."OccurredAt") AS "UpdatedAt"
            FROM exchange.audit_entry e WHERE e."EntityType" = 'ResourceDefinition' AND e."EntityId" = c."Id"
        ) a ON true
        """;

    public async Task<T> ReadSnapshotAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var result = await read();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public Task<ResourceView?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Database.SqlQueryRaw<ResourceView>(Projection + """ WHERE c."Id" = @id""", Parameter("id", NpgsqlDbType.Uuid, id))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<Unit?> FindBaseUnitAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.Set<UnitDefinitionRow>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id && !x.Archived, cancellationToken);
        return row is null ? null : new Unit(row.Id, row.Code, (Dimension)row.Dimension, row.ToBaseFactor);
    }

    public Task<bool> IsInUseAsync(Guid id, DateTimeOffset at, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM metering.meter m WHERE NOT m."Archived" AND m."ResourceId" = {id}
                UNION ALL
                SELECT 1 FROM metering.metering_point p WHERE NOT p."Archived" AND p."ResourceId" = {id}
                UNION ALL
                SELECT 1 FROM calculation.tariff t CROSS JOIN LATERAL jsonb_array_elements(t."Rates") rate
                WHERE NOT t."Archived" AND (rate->>'ResourceId')::uuid = {id}
                UNION ALL
                SELECT 1 FROM calculation.tariff_assignment a WHERE NOT a."Archived" AND a."ResourceId" = {id}
                  AND (a."EffectiveTo" IS NULL OR a."EffectiveTo" > {at})
                UNION ALL
                SELECT 1 FROM analytics.budget b WHERE NOT b."Archived" AND b."ResourceId" = {id}
            ) AS "Value"
            """).SingleAsync(cancellationToken);

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM customization.resource_definition")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<ResourceView>> ListAsync(DirectoryFilters filters, long highWater,
        DirectoryPosition? after, CancellationToken cancellationToken)
    {
        var sql = Projection + """

            WHERE c."DirectorySequence" <= @high_water AND (@archived OR NOT c."Archived")
              AND (@search IS NULL OR strpos(lower(c."Code"), lower(@search)) > 0 OR strpos(lower(c."DisplayName"), lower(@search)) > 0)
            """ + Paging("""coalesce(a."CreatedAt", c."RecordedAt")""", "c.\"Id\"", filters.Sort);
        return await db.Database.SqlQueryRaw<ResourceView>(sql, Parameters(filters, highWater, after, default)).ToListAsync(cancellationToken);
    }

    public async Task<ResourceView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset now,
        Func<Task> authorize, Func<Task<ResourceView>> command, CancellationToken cancellationToken)
    {
        try
        {
            return await commands.ExecuteAsync(actorId, operation, id, key, now, operation == "createResource" ? 201 : 200,
                authorize, command, cancellationToken);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_resource_definition_Code" })
        {
            throw new AccessCommandException("invalidState", "The resource code is already registered.");
        }
    }
}
