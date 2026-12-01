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
using static Energo.Infrastructure.Metering.PostgresMeteringPointStore;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Analytics;

internal sealed class PostgresAnomalyJournalStore(EnergoDbContext db, AccessCommandTransaction commands) : IAnomalyJournalStore
{
    private static readonly string Projection = BranchAccess + "\n" + """
        SELECT a.* FROM analytics.anomaly a
        JOIN branch_access visible ON visible."Id" = a."BranchId"
        """;

    public async Task<AnomalyView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + """ WHERE a."Id" = @id AND a."RuleId" IS NOT NULL """;
        object[] parameters = [Parameter("id", NpgsqlDbType.Uuid, id), Parameter("now", NpgsqlDbType.TimestampTz, at),
            .. ScopeParameters(permissions)];
        var rows = await db.Set<AnomalyRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToArrayAsync(cancellationToken);
        return (await MapAsync(rows, cancellationToken)).SingleOrDefault();
    }

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM analytics.anomaly")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<AnomalyView>> ListAsync(DirectoryFilters filters, BranchSecurity permissions, long water,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + "\n" + """
            JOIN LATERAL (
                SELECT min(e."OccurredAt") AS created FROM exchange.audit_entry e
                WHERE e."EntityType" = 'Anomaly' AND e."EntityId" = a."Id"
            ) audit ON true
            WHERE a."RuleId" IS NOT NULL AND a."DirectorySequence" <= @high_water AND (@archived OR NOT a."Archived")
              AND (@branch IS NULL OR a."BranchId" = @branch) AND (@region IS NULL OR visible.region = @region)
              AND (@search IS NULL OR strpos(lower(a."RuleCode"), lower(@search)) > 0
                  OR strpos(lower(a."Evaluation"->>'Reason'), lower(@search)) > 0)
            """ + Paging("audit.created", "a.\"Id\"", filters.Sort);
        object[] parameters = [.. Parameters(filters, water, after, at), .. ScopeParameters(permissions)];
        var rows = await db.Set<AnomalyRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToArrayAsync(cancellationToken);
        return await MapAsync(rows, cancellationToken);
    }

    public Task<AnomalyView> ExecuteAsync(Guid actorId, string operation, Guid id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<AnomalyView>> command, CancellationToken cancellationToken) =>
        commands.ExecuteAsync(actorId, operation, id, key, at, 200, authorize, command, cancellationToken);

    private async Task<AnomalyView[]> MapAsync(AnomalyRow[] rows, CancellationToken cancellationToken)
    {
        if (rows.Length == 0) return [];
        var ids = rows.Select(x => x.Id).ToArray();
        var timestamps = await db.Set<AuditEntryRow>().AsNoTracking().Where(x => x.EntityType == nameof(Anomaly) && ids.Contains(x.EntityId))
            .GroupBy(x => x.EntityId).Select(g => new { Id = g.Key, Created = g.Min(x => x.OccurredAt) })
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        return rows.Select(row =>
        {
            var anomaly = StorageMapper.FromRow(row);
            var facts = anomaly.Evidence!;
            return new AnomalyView(anomaly.Id, anomaly.Version, anomaly.BranchId, anomaly.RuleCode, facts.Period.From, facts.Period.To,
                facts.Severity, anomaly.Evaluation.Reason, facts.Metric, anomaly.State, facts.RuleId, timestamps[anomaly.Id].Created);
        }).ToArray();
    }
}
