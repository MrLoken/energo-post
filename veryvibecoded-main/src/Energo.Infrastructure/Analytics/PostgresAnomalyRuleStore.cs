using Energo.Application.Modules.Access;
using Energo.Application.Modules.Analytics;
using Energo.Application.Modules.Registry;
using Energo.Domain.Modules.Analytics;
using Energo.Infrastructure.Identity;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Analytics;

internal sealed class PostgresAnomalyRuleStore(EnergoDbContext db, AccessCommandTransaction commands) : IAnomalyRuleStore
{
    private const string Projection = "WITH " + BranchLocations + "\nSELECT r.* FROM analytics.anomaly_rule r";

    public async Task<AnomalyRuleView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        var sql = Projection + " WHERE r.\"Id\" = @id AND " + AssignmentVisible;
        object[] parameters = [Parameter("id", NpgsqlDbType.Uuid, id), Parameter("now", NpgsqlDbType.TimestampTz, at),
            .. ScopeParameters(permissions)];
        var rows = await db.Set<AnomalyRuleRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToArrayAsync(cancellationToken);
        return (await MapAsync(rows, cancellationToken)).SingleOrDefault();
    }

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM analytics.anomaly_rule")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<AnomalyRuleView>> ListAsync(DirectoryFilters filters, BranchSecurity permissions,
        long water, DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + "\n" + """
            JOIN LATERAL (
                SELECT min(e."OccurredAt") AS created FROM exchange.audit_entry e
                WHERE e."EntityType" = 'AnomalyRule' AND e."EntityId" = r."Id"
            ) audit ON true
            WHERE
            """ + "\n" + AssignmentVisible + " AND " + FiltersIntersect + " AND " + AssignmentMatchesFilters + """

              AND r."DirectorySequence" <= @high_water AND (@archived OR NOT r."Archived")
              AND (@search IS NULL OR strpos(lower(r."Name"), lower(@search)) > 0)
            """ + Paging("audit.created", "r.\"Id\"", filters.Sort);
        object[] parameters = [.. Parameters(filters, water, after, at), .. ScopeParameters(permissions)];
        var rows = await db.Set<AnomalyRuleRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToArrayAsync(cancellationToken);
        return await MapAsync(rows, cancellationToken);
    }

    public Task<bool> ResourceIsActiveAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<ResourceDefinitionRow>().AnyAsync(resource => resource.Id == id && !resource.Archived, cancellationToken);

    public Task<AnomalyRuleView> ExecuteAsync(Guid actorId, string operation, Guid? target, AccessCommandKey key, DateTimeOffset at,
        int status, Func<Task> authorize, Func<Task<AnomalyRuleView>> command, CancellationToken cancellationToken) =>
        commands.ExecuteAsync(actorId, operation, target, key, at, status, authorize, command, cancellationToken);

    private async Task<AnomalyRuleView[]> MapAsync(AnomalyRuleRow[] rows, CancellationToken cancellationToken)
    {
        if (rows.Length == 0) return [];
        var ids = rows.Select(x => x.Id).ToArray();
        var timestamps = await db.Set<AuditEntryRow>().AsNoTracking()
            .Where(x => x.EntityType == nameof(AnomalyRule) && ids.Contains(x.EntityId))
            .GroupBy(x => x.EntityId).Select(g => new { Id = g.Key, Created = g.Min(x => x.OccurredAt), Updated = g.Max(x => x.OccurredAt) })
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        return rows.Select(row =>
        {
            var rule = StorageMapper.FromRow(row);
            var settings = rule.Settings;
            var times = timestamps[rule.Id];
            return new AnomalyRuleView(rule.Id, rule.Version, settings.Name, settings.Kind, settings.ResourceId,
                settings.Scope.Kind, settings.Scope.RegionId, settings.Scope.BranchIds.Order().ToArray(), settings.Threshold,
                settings.MinimumHistoryPeriods, settings.Enabled, times.Created, times.Updated, rule.Archived);
        }).ToArray();
    }
}
