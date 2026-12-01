using System.Data;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Customization;
using Energo.Application.Modules.Registry;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Exchange;
using Energo.Domain.Modules.Maintenance;
using Energo.Domain.Modules.Registry;
using Energo.Infrastructure.Identity;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;

namespace Energo.Infrastructure.Registry;

internal sealed class PostgresBranchStore(EnergoDbContext db, AccessCommandTransaction commands,
    IRoleAdministrationStore locations) : IBranchStore
{
    private static readonly Guid ExtensionTypeId = Guid.Parse("24ef3940-7356-5e57-a289-6461108d1d03");

    internal const string From = """
        FROM registry.branch b
        JOIN LATERAL (
            SELECT (e->'Value'->>'RegionId')::uuid AS region
            FROM jsonb_array_elements(b."Parameters"->'Entries') e
            ORDER BY CASE WHEN (e->'Period'->>'From')::timestamptz <= @now THEN 0 ELSE 1 END,
                CASE WHEN (e->'Period'->>'From')::timestamptz <= @now
                    THEN (e->'Period'->>'From')::timestamptz END DESC,
                (e->'Period'->>'From')::timestamptz
            LIMIT 1
        ) location ON true
        """;

    internal const string Visible = """
        (@network OR b."Id" = ANY(@allowed_branches) OR location.region = ANY(@allowed_regions))
        """;

    public async Task<T> ReadSnapshotAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var result = await read();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM registry.branch")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<BranchView>> ListAsync(BranchSecurity permissions, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = "SELECT b.* " + From + """

            JOIN LATERAL (
                SELECT min(e."OccurredAt") AS created FROM exchange.audit_entry e
                WHERE e."EntityType" = 'Branch' AND e."EntityId" = b."Id"
            ) audit ON true
            WHERE
            """ + Visible + """

              AND b."DirectorySequence" <= @high_water AND (@archived OR NOT b."Archived")
              AND (@branch IS NULL OR b."Id" = @branch)
              AND (@region IS NULL OR location.region = @region)
              AND (@search IS NULL OR strpos(lower(b."Code"), lower(@search)) > 0 OR strpos(lower(b."Name"), lower(@search)) > 0)
            """ + Paging("""coalesce(audit.created, b."RecordedAt")""", "b.\"Id\"", filters.Sort);
        object[] parameters = [.. Parameters(filters, highWater, after, at), .. ScopeParameters(permissions)];
        var rows = await db.Set<BranchRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return await MapAsync(rows, at, cancellationToken);
    }

    public async Task<BranchView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = "SELECT b.* " + From + """ WHERE b."Id" = @id AND """ + Visible;
        object[] parameters = [Parameter("id", NpgsqlDbType.Uuid, id), Parameter("now", NpgsqlDbType.TimestampTz, at),
            .. ScopeParameters(permissions)];
        var rows = await db.Set<BranchRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return (await MapAsync(rows, at, cancellationToken)).SingleOrDefault();
    }

    public Task<bool> IsValidTypeAsync(Guid id, CancellationToken cancellationToken) =>
        (from item in db.Set<CatalogItemRow>()
         join catalog in db.Set<CatalogDefinitionRow>() on item.CatalogId equals catalog.Id
         where item.Id == id && !item.Archived && !catalog.Archived && catalog.Kind == (int)CatalogKind.ObjectTypes
         select item.Id).AnyAsync(cancellationToken);

    public Task<bool> IsActiveRegionAsync(Guid regionId, CancellationToken cancellationToken) =>
        locations.IsActiveRegionAsync(regionId, cancellationToken);

    public async Task<bool> UsersAvailableAsync(Guid[] ids, ObjectLocation target, BranchSecurity permissions,
        CancellationToken cancellationToken)
    {
        if (ids.Length == 0) return true;
        if (await db.Users.CountAsync(x => ids.Contains(x.Id) && x.IsActive, cancellationToken) != ids.Length) return false;
        if (permissions.Scopes.Any(x => x.Kind == ScopeKind.Network)) return true;

        var roles = await db.Set<RoleAssignmentRow>().AsNoTracking()
            .Where(x => ids.Contains(x.UserId) && !x.Archived).ToListAsync(cancellationToken);
        var available = roles.Where(x => StorageMapper.FromRow(x).Scope.Covers(target)).Select(x => x.UserId).ToHashSet();
        return ids.All(available.Contains);
    }

    public async Task<bool> AttachmentsAvailableAsync(Guid[] files, Guid branchId, CancellationToken cancellationToken) =>
        files.Length == 0 || await db.Set<StoredFileRow>().CountAsync(x => files.Contains(x.Id)
            && x.BranchId == branchId && !x.Archived && x.State == (int)FileState.Ready, cancellationToken) == files.Length;

    public async Task<EntitySchema?> PublishedSchemaAsync(CancellationToken cancellationToken)
    {
        var row = await db.Set<EntitySchemaRow>().AsNoTracking().Where(x => x.TypeId == ExtensionTypeId
            && !x.Archived && x.State == (int)DefinitionState.Published).OrderByDescending(x => x.SchemaVersion)
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : StorageMapper.FromRow(row);
    }

    public async Task<bool> FieldsReferencesAvailableAsync(IReadOnlyDictionary<Guid, FieldValue> fields,
        BranchSecurity permissions, CancellationToken cancellationToken)
    {
        var references = fields.Values.OfType<ReferenceValue>().Select(x => (x.RecordId, x.TypeId)).Distinct().ToArray();
        if (references.Length == 0) return true;
        var ids = references.Select(x => x.RecordId).Distinct().ToArray();
        var found = await db.Set<CustomRecordRow>().AsNoTracking().Where(x => ids.Contains(x.Id) && !x.Archived)
            .Select(x => new { x.Id, x.TypeId, x.Scope }).ToListAsync(cancellationToken);
        var accessible = new HashSet<(Guid, Guid)>();
        var network = permissions.Scopes.Any(x => x.Kind == ScopeKind.Network);
        foreach (var row in found)
        {
            var scope = StorageMapper.FromData(row.Scope);
            if (network || scope.Kind == ScopeKind.Region && permissions.Scopes.Any(x => x.Kind == ScopeKind.Region && x.RegionId == scope.RegionId))
                accessible.Add((row.Id, row.TypeId));
            else if (scope.Kind == ScopeKind.Branches)
            {
                var branches = await locations.LocateBranchesAsync(scope.BranchIds.ToArray(), DateTimeOffset.UtcNow, false, cancellationToken);
                if (branches.Count == scope.BranchIds.Count && branches.All(permissions.Covers))
                    accessible.Add((row.Id, row.TypeId));
            }
        }
        return references.All(accessible.Contains);
    }

    public Task<bool> HasUnfinishedWorkAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<WorkOrderRow>().AnyAsync(x => x.BranchId == id && !x.Archived
            && x.State != (int)WorkState.Accepted && x.State != (int)WorkState.Cancelled, cancellationToken);

    public void StageExternalIds(Guid id, BranchExternalId[] externalIds) =>
        db.Set<ExternalIdentifierRow>().AddRange(externalIds.Select(x => new ExternalIdentifierRow
        {
            EntityId = id, EntityType = nameof(Branch), Source = x.Source, ExternalValue = x.Value
        }));

    public async Task<BranchView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<BranchView>> command, CancellationToken cancellationToken)
    {
        try
        {
            return await commands.ExecuteAsync(actorId, operation, id, key, at, operation == "createBranch" ? 201 : 200,
                authorize, command, cancellationToken);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_branch_Code" or "PK_external_identifier" })
        {
            throw new AccessCommandException("invalidState", "A branch code or external identifier is already registered.");
        }
    }

    private async Task<BranchView[]> MapAsync(IReadOnlyList<BranchRow> rows, DateTimeOffset at, CancellationToken cancellationToken)
    {
        if (rows.Count == 0) return [];
        var ids = rows.Select(x => x.Id).ToArray();
        var timestamps = await db.Set<AuditEntryRow>().Where(x => x.EntityType == nameof(Branch) && ids.Contains(x.EntityId))
            .GroupBy(x => x.EntityId).Select(g => new { Id = g.Key, Created = g.Min(x => x.OccurredAt), Updated = g.Max(x => x.OccurredAt) })
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var external = await db.Set<ExternalIdentifierRow>().AsNoTracking()
            .Where(x => x.EntityType == nameof(Branch) && ids.Contains(x.EntityId)).OrderBy(x => x.Source).ThenBy(x => x.ExternalValue)
            .ToListAsync(cancellationToken);
        var externalByBranch = external.ToLookup(x => x.EntityId, x => new BranchExternalId(x.Source, x.ExternalValue));
        return rows.Select(row =>
        {
            var branch = StorageMapper.FromRow(row);
            var entries = branch.Parameters.Entries;
            var effective = entries.LastOrDefault(x => x.Period.From <= at) ?? entries[0];
            var now = effective.Value;
            var firstZone = TimeZoneInfo.FindSystemTimeZoneById(entries[0].Value.TimeZoneId);
            var lastZone = TimeZoneInfo.FindSystemTimeZoneById(entries[^1].Value.TimeZoneId);
            var start = branch.OperationFrom ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(entries[0].Period.From, firstZone).DateTime);
            var end = branch.OperationFrom.HasValue ? branch.OperationTo
                : entries[^1].Period.To is { } to ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(to, lastZone).DateTime) : null;
            var time = timestamps.GetValueOrDefault(branch.Id);
            return new BranchView(branch.Id, branch.Version, branch.Code, branch.Name, branch.Address, branch.TypeId, branch.Floors,
                now.RegionId, now.Area, now.TimeZoneId, now.OpeningHours.ToArray(), now.Exceptions.ToArray(), branch.ResponsibleUserIds.ToArray(),
                start, end, branch.PhotoFileIds.ToArray(), branch.DocumentFileIds.ToArray(),
                branch.Fields.ToDictionary(x => x.Key, x => CatalogEntryField.FromValue(x.Value)), externalByBranch[branch.Id].ToArray(),
                time?.Created ?? row.RecordedAt, time?.Updated ?? row.RecordedAt, branch.Archived);
        }).ToArray();
    }

    internal static object[] ScopeParameters(BranchSecurity security) =>
    [
        Parameter("network", NpgsqlDbType.Boolean, security.Scopes.Any(x => x.Kind == ScopeKind.Network)),
        Parameter("allowed_branches", NpgsqlDbType.Array | NpgsqlDbType.Uuid, security.Scopes.SelectMany(x => x.BranchIds).Distinct().ToArray()),
        Parameter("allowed_regions", NpgsqlDbType.Array | NpgsqlDbType.Uuid,
            security.Scopes.Where(x => x.Kind == ScopeKind.Region).Select(x => x.RegionId!.Value).Distinct().ToArray())
    ];
}
