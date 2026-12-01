using System.Data;
using System.Text.Json;
using Energo.Application.Modules.Access;
using Energo.Domain.Modules.Access;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace Energo.Infrastructure.Identity;

internal sealed class PostgresAccessDirectoryReader(EnergoDbContext db) : IAccessDirectoryReader
{
    internal const string BranchLocations = """
        branch_locations AS (
            SELECT b."Id", (e->'Value'->>'RegionId')::uuid AS region
            FROM registry.branch b
            CROSS JOIN LATERAL jsonb_array_elements(b."Parameters"->'Entries') e
            WHERE (e->'Period'->>'From')::timestamptz <= @now
              AND ((e->'Period'->>'To') IS NULL OR @now < (e->'Period'->>'To')::timestamptz)
        )
        """;

    internal const string AssignmentMatchesFilters = """
        (@branch IS NULL OR
            (r."Scope"->>'Kind')::int = 0 OR
            ((r."Scope"->>'Kind')::int = 1 AND EXISTS (
                SELECT 1 FROM branch_locations l WHERE l."Id" = @branch AND l.region = (r."Scope"->>'RegionId')::uuid
            )) OR r."Scope"->'BranchIds' ? @branch::text
        )
        AND (@region IS NULL OR
            (r."Scope"->>'Kind')::int = 0 OR
            (r."Scope"->>'RegionId')::uuid = @region OR EXISTS (
                SELECT 1 FROM branch_locations l
                WHERE l.region = @region AND r."Scope"->'BranchIds' ? l."Id"::text
            )
        )
        """;

    internal const string FiltersIntersect = """
        (@branch IS NULL OR EXISTS (
            SELECT 1 FROM branch_locations l WHERE l."Id" = @branch AND (@region IS NULL OR l.region = @region)
        )) AND (@region IS NULL OR EXISTS (SELECT 1 FROM registry.region g WHERE g."Id" = @region))
        """;

    internal const string AssignmentVisible = """
        (@network OR ((r."Scope"->>'Kind')::int = 1 AND (r."Scope"->>'RegionId')::uuid = ANY(@allowed_regions))
            OR ((r."Scope"->>'Kind')::int = 2 AND NOT EXISTS (
                SELECT 1 FROM jsonb_array_elements_text(r."Scope"->'BranchIds') b(id)
                WHERE NOT (b.id::uuid = ANY(@allowed_branches)) AND NOT EXISTS (
                    SELECT 1 FROM branch_locations l WHERE l."Id" = b.id::uuid AND l.region = ANY(@allowed_regions)
                )
            )))
        """;

    public async Task<T> ReadSnapshotAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var result = await read();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public async Task<DirectoryScope?> FindScopeAsync(Guid actorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var assignments = await (from role in db.Set<RoleAssignmentRow>()
                                 join user in db.Users on role.UserId equals user.Id
                                 where user.Id == actorId && user.IsActive && !user.IsService
                                       && !role.Archived && role.Role == (int)Role.Administrator
                                 orderby role.Id
                                 select new { role.Id, role.Version, role.Scope }).ToListAsync(cancellationToken);
        if (assignments.Count == 0) return null;
        var network = assignments.Any(x => x.Scope.Kind == (int)ScopeKind.Network);
        var regions = assignments.Where(x => x.Scope.Kind == (int)ScopeKind.Region).Select(x => x.Scope.RegionId!.Value).Distinct().ToArray();
        var branches = assignments.SelectMany(x => x.Scope.BranchIds).Distinct().ToArray();
        var version = JsonSerializer.Serialize(assignments.Select(x => new { x.Id, x.Version }));
        if (!network && regions.Length > 0)
        {
            var topology = await db.Database.SqlQueryRaw<string>("WITH " + BranchLocations + """
                 SELECT md5(coalesce(string_agg("Id"::text || ':' || region::text, ',' ORDER BY "Id"), '')) AS "Value"
                 FROM branch_locations WHERE region = ANY(@allowed_regions)
                """, Parameter("now", NpgsqlDbType.TimestampTz, now),
                Parameter("allowed_regions", NpgsqlDbType.Array | NpgsqlDbType.Uuid, regions)).ToListAsync(cancellationToken);
            version += topology.Single();
        }
        return new(network, regions, branches, version);
    }

    public Task<long> ReadHighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"""
            SELECT greatest(
                coalesce((SELECT max("DirectorySequence") FROM access."AspNetUsers"), 0),
                coalesce((SELECT max("DirectorySequence") FROM access.role_assignment), 0)
            ) AS "Value"
            """).SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<DirectoryEntry<ManagedUser>>> ListUsersAsync(DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var sql = "WITH " + BranchLocations + """
            SELECT u."Id", u."Version", u."DisplayName", u."Email", u."IsService", u."IsActive", u."CreatedAt"
            FROM access."AspNetUsers" u
            WHERE u."DirectorySequence" <= @high_water
              AND (@archived OR u."IsActive")
              AND (@search IS NULL OR strpos(lower(u."DisplayName"), lower(@search)) > 0
                   OR strpos(lower(u."Email"), lower(@search)) > 0)
              AND
            """ + FiltersIntersect + """
              AND ((@branch IS NULL AND @region IS NULL) OR EXISTS (
                   SELECT 1 FROM access.role_assignment r WHERE r."UserId" = u."Id"
                     AND r."DirectorySequence" <= @high_water AND (@archived OR NOT r."Archived") AND
            """ + AssignmentMatchesFilters + ")) " + Paging("u.\"CreatedAt\"", "u.\"Id\"", filters.Sort);
        var rows = await db.Database.SqlQueryRaw<UserRow>(sql, Parameters(filters, highWater, after, now))
            .ToListAsync(cancellationToken);
        return rows.Select(x => new DirectoryEntry<ManagedUser>(
            new(x.Id, x.Version, x.DisplayName, x.Email, x.IsService, x.IsActive), new(x.CreatedAt, x.Id))).ToArray();
    }

    public async Task<IReadOnlyList<DirectoryEntry<ManagedRoleAssignment>>> ListRolesAsync(DirectoryFilters filters, DirectoryScope scope,
        long highWater, DirectoryPosition? after, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var sql = "WITH " + BranchLocations + """
            SELECT r."Id", r."Version", r."Archived", r."UserId", r."Role", (r."Scope"->>'Kind')::int AS "ScopeKind",
                   (r."Scope"->>'RegionId')::uuid AS "RegionId",
                   ARRAY(SELECT value::uuid FROM jsonb_array_elements_text(r."Scope"->'BranchIds') ORDER BY value) AS "BranchIds",
                   a."CreatedAt", a."UpdatedAt"
            FROM access.role_assignment r
            JOIN access."AspNetUsers" u ON u."Id" = r."UserId"
            JOIN LATERAL (
                SELECT min(e."OccurredAt") AS "CreatedAt", max(e."OccurredAt") AS "UpdatedAt"
                FROM exchange.audit_entry e WHERE e."EntityType" = 'RoleAssignment' AND e."EntityId" = r."Id"
            ) a ON a."CreatedAt" IS NOT NULL
            WHERE r."DirectorySequence" <= @high_water
              AND (@archived OR NOT r."Archived")
              AND (@search IS NULL OR strpos(lower(u."DisplayName"), lower(@search)) > 0
                   OR strpos(lower(u."Email"), lower(@search)) > 0)
              AND
            """ + FiltersIntersect + " AND " + AssignmentVisible + " AND " + AssignmentMatchesFilters
            + Paging("a.\"CreatedAt\"", "r.\"Id\"", filters.Sort);
        object[] parameters = [.. Parameters(filters, highWater, after, now),
            Parameter("network", NpgsqlDbType.Boolean, scope.Network),
            Parameter("allowed_regions", NpgsqlDbType.Array | NpgsqlDbType.Uuid, scope.Regions),
            Parameter("allowed_branches", NpgsqlDbType.Array | NpgsqlDbType.Uuid, scope.Branches)];
        var rows = await db.Database.SqlQueryRaw<RoleRow>(sql, parameters).ToListAsync(cancellationToken);
        return rows.Select(x => new DirectoryEntry<ManagedRoleAssignment>(
            new(x.Id, x.Version, x.Archived, x.UserId, (Role)x.Role, (ScopeKind)x.ScopeKind, x.RegionId, x.BranchIds,
                x.CreatedAt, x.UpdatedAt), new(x.CreatedAt, x.Id))).ToArray();
    }

    internal static string Paging(string date, string id, DirectorySort sort) => sort switch
    {
        DirectorySort.Created => $" AND (@after_id IS NULL OR ({date}, {id}) > (@after_date, @after_id)) ORDER BY {date}, {id} LIMIT @limit",
        DirectorySort.Newest => $" AND (@after_id IS NULL OR ({date}, {id}) < (@after_date, @after_id)) ORDER BY {date} DESC, {id} DESC LIMIT @limit",
        DirectorySort.Id => $" AND (@after_id IS NULL OR {id} > @after_id) ORDER BY {id} LIMIT @limit",
        _ => throw new ArgumentOutOfRangeException(nameof(sort))
    };

    internal static object[] Parameters(DirectoryFilters filters, long highWater, DirectoryPosition? after, DateTimeOffset now) =>
    [
        Parameter("now", NpgsqlDbType.TimestampTz, now),
        Parameter("branch", NpgsqlDbType.Uuid, filters.BranchId),
        Parameter("region", NpgsqlDbType.Uuid, filters.RegionId),
        Parameter("search", NpgsqlDbType.Text, filters.Search),
        Parameter("archived", NpgsqlDbType.Boolean, filters.IncludeArchived),
        Parameter("high_water", NpgsqlDbType.Bigint, highWater),
        Parameter("after_id", NpgsqlDbType.Uuid, after?.Id),
        Parameter("after_date", NpgsqlDbType.TimestampTz, after?.CreatedAt),
        Parameter("limit", NpgsqlDbType.Integer, filters.Limit + 1)
    ];

    internal static NpgsqlParameter Parameter(string name, NpgsqlDbType type, object? value) =>
        new(name, type) { Value = value ?? DBNull.Value };

    private sealed record UserRow(Guid Id, long Version, string DisplayName, string Email, bool IsService, bool IsActive,
        DateTimeOffset CreatedAt);

    private sealed record RoleRow(Guid Id, long Version, bool Archived, Guid UserId, int Role, int ScopeKind, Guid? RegionId,
        Guid[] BranchIds, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
}
