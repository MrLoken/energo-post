using System.Data;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Customization;
using Energo.Infrastructure.Identity;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;

namespace Energo.Infrastructure.Customization;

internal sealed class PostgresCatalogStore(EnergoDbContext db, AccessCommandTransaction commands) : ICatalogStore
{
    private const string Projection = """
        SELECT c."Id", c."Version", c."Code", c."Name", c."Kind", c."Archived",
            coalesce(a."CreatedAt", c."RecordedAt") AS "CreatedAt", coalesce(a."UpdatedAt", c."RecordedAt") AS "UpdatedAt"
        FROM customization.catalog c
        JOIN LATERAL (
            SELECT min(e."OccurredAt") AS "CreatedAt", max(e."OccurredAt") AS "UpdatedAt"
            FROM exchange.audit_entry e WHERE e."EntityType" = 'CatalogDefinition' AND e."EntityId" = c."Id"
        ) a ON true
        """;

    public async Task<T> ReadSnapshotAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var result = await read();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public Task<CatalogView?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Database.SqlQueryRaw<CatalogView>(Projection + """ WHERE c."Id" = @id""", Parameter("id", NpgsqlDbType.Uuid, id))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<bool> HasActiveEntriesAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<CatalogItemRow>().AnyAsync(x => x.CatalogId == id && !x.Archived, cancellationToken);

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM customization.catalog")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<CatalogView>> ListAsync(DirectoryFilters filters, long highWater,
        DirectoryPosition? after, CancellationToken cancellationToken)
    {
        var sql = Projection + """

            WHERE c."DirectorySequence" <= @high_water AND (@archived OR NOT c."Archived")
              AND (@search IS NULL OR strpos(lower(c."Code"), lower(@search)) > 0 OR strpos(lower(c."Name"), lower(@search)) > 0)
            """ + Paging("""coalesce(a."CreatedAt", c."RecordedAt")""", "c.\"Id\"", filters.Sort);
        return await db.Database.SqlQueryRaw<CatalogView>(sql, Parameters(filters, highWater, after, default)).ToListAsync(cancellationToken);
    }

    public async Task<CatalogView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset now,
        Func<Task> authorize, Func<Task<CatalogView>> command, CancellationToken cancellationToken)
    {
        try
        {
            return await commands.ExecuteAsync(actorId, operation, id, key, now, operation == "createCatalog" ? 201 : 200,
                authorize, command, cancellationToken);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_catalog_Code" })
        {
            throw new AccessCommandException("invalidState", "The catalog code is already registered.");
        }
    }
}
