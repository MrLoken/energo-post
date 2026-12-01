using System.Data;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Customization;
using Energo.Infrastructure.Identity;
using Energo.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;

namespace Energo.Infrastructure.Customization;

internal sealed class PostgresUnitStore(EnergoDbContext db, AccessCommandTransaction commands) : IUnitStore
{
    private const string Projection = """
        SELECT c."Id", c."Version", c."Code", c."Name", c."Dimension", c."ToBaseFactor", c."Archived",
            coalesce(a."CreatedAt", c."RecordedAt") AS "CreatedAt", coalesce(a."UpdatedAt", c."RecordedAt") AS "UpdatedAt"
        FROM customization.unit c
        JOIN LATERAL (
            SELECT min(e."OccurredAt") AS "CreatedAt", max(e."OccurredAt") AS "UpdatedAt"
            FROM exchange.audit_entry e WHERE e."EntityType" = 'UnitDefinition' AND e."EntityId" = c."Id"
        ) a ON true
        """;

    public async Task<T> ReadSnapshotAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var result = await read();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public Task<UnitView?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Database.SqlQueryRaw<UnitView>(Projection + """ WHERE c."Id" = @id""", Parameter("id", NpgsqlDbType.Uuid, id))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<bool> IsInUseAsync(Guid id, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM customization.resource_definition r
                WHERE NOT r."Archived" AND (r."BaseUnit"->>'Id')::uuid = {id}
                UNION ALL
                SELECT 1 FROM metering.metering_point p WHERE NOT p."Archived" AND p."UnitId" = {id}
                UNION ALL
                SELECT 1 FROM metering.installation i CROSS JOIN LATERAL jsonb_array_elements(i."Registers") register
                WHERE NOT i."Archived" AND (i."EffectiveTo" IS NULL OR i."EffectiveTo" > CURRENT_TIMESTAMP)
                  AND (register->>'UnitId')::uuid = {id}
                UNION ALL
                SELECT 1 FROM calculation.tariff t CROSS JOIN LATERAL jsonb_array_elements(t."Rates") rate
                WHERE NOT t."Archived" AND (rate->>'UnitId')::uuid = {id}
                UNION ALL
                SELECT 1 FROM customization.entity_schema s CROSS JOIN LATERAL jsonb_each(s."Fields") AS f(key,value)
                WHERE NOT s."Archived" AND (f.value->>'UnitId')::uuid = {id}
            ) AS "Value"
            """).SingleAsync(cancellationToken);

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM customization.unit")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<UnitView>> ListAsync(DirectoryFilters filters, long highWater,
        DirectoryPosition? after, CancellationToken cancellationToken)
    {
        var sql = Projection + """

            WHERE c."DirectorySequence" <= @high_water AND (@archived OR NOT c."Archived")
              AND (@search IS NULL OR strpos(lower(c."Code"), lower(@search)) > 0 OR strpos(lower(c."Name"), lower(@search)) > 0)
            """ + Paging("""coalesce(a."CreatedAt", c."RecordedAt")""", "c.\"Id\"", filters.Sort);
        return await db.Database.SqlQueryRaw<UnitView>(sql, Parameters(filters, highWater, after, default)).ToListAsync(cancellationToken);
    }

    public async Task<UnitView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset now,
        Func<Task> authorize, Func<Task<UnitView>> command, CancellationToken cancellationToken)
    {
        try
        {
            return await commands.ExecuteAsync(actorId, operation, id, key, now, operation == "createUnit" ? 201 : 200,
                authorize, command, cancellationToken);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_unit_Code" })
        {
            throw new AccessCommandException("invalidState", "The unit code is already registered.");
        }
    }
}
