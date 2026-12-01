using Energo.Application.Modules.Access;
using Energo.Application.Modules.Calculation;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Calculation;
using Energo.Infrastructure.Identity;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;
using static Energo.Infrastructure.Metering.PostgresMeteringPointStore;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Calculation;

internal sealed class PostgresAllocationStore(EnergoDbContext db, AccessCommandTransaction commands) : IAllocationStore
{
    private static readonly string Projection = BranchAccess + "\n" + """
        SELECT a.* FROM calculation.allocation_rule a
        JOIN metering.metering_point p ON p."Id" = a."PointId"
        """;
    private static readonly string Visible = AllRecipientsVisible + " AND " + """
        NOT EXISTS (
            SELECT 1 FROM jsonb_array_elements(a."Recipients") recipient
            WHERE NOT EXISTS (SELECT 1 FROM branch_access b WHERE b."Id" = (recipient->>'BranchId')::uuid)
        )
        """;

    public async Task<AllocationView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + """ WHERE a."Id" = @id AND """ + Visible;
        object[] arguments = [Parameter("id", NpgsqlDbType.Uuid, id), Parameter("now", NpgsqlDbType.TimestampTz, at),
            .. ScopeParameters(permissions)];
        var rows = await db.Set<AllocationRuleRow>().FromSqlRaw(sql, arguments).AsNoTracking().ToArrayAsync(cancellationToken);
        return (await MapAsync(rows, cancellationToken)).SingleOrDefault();
    }

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM calculation.allocation_rule")
            .SingleAsync(cancellationToken);

    public Task<AllocationAreaDependency[]> AffectedByAreaAsync(Guid branchId, Guid? spaceId, EffectivePeriod period,
        CancellationToken cancellationToken) =>
        db.Database.SqlQueryRaw<AllocationAreaDependency>("""
            SELECT a."PointId", greatest(a."EffectiveFrom", @start) AS "From", least(a."EffectiveTo", @end) AS "To"
            FROM calculation.allocation_rule a
            WHERE a."Published" AND NOT a."Archived" AND a."Method" = @method
              AND (@end IS NULL OR a."EffectiveFrom" < @end) AND (a."EffectiveTo" IS NULL OR a."EffectiveTo" > @start)
              AND EXISTS (
                SELECT 1 FROM jsonb_array_elements(a."Recipients") recipient
                WHERE (recipient->>'BranchId')::uuid = @branch
                  AND (recipient->>'SpaceId')::uuid IS NOT DISTINCT FROM @space
              )
            """, Parameter("method", NpgsqlDbType.Integer, (int)AllocationMethod.HistoricalArea),
            Parameter("start", NpgsqlDbType.TimestampTz, period.From), Parameter("end", NpgsqlDbType.TimestampTz, period.To),
            Parameter("branch", NpgsqlDbType.Uuid, branchId), Parameter("space", NpgsqlDbType.Uuid, spaceId))
            .ToArrayAsync(cancellationToken);

    public async Task<IReadOnlyList<AllocationView>> ListAsync(DirectoryFilters filters, BranchSecurity permissions, long water,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + "\n" + """
            JOIN LATERAL (
                SELECT min(e."OccurredAt") AS created FROM exchange.audit_entry e
                WHERE e."EntityType" = 'AllocationRule' AND e."EntityId" = a."Id"
            ) audit ON true
            """ + " WHERE " + Visible + " AND " + RecipientFilter + """

            AND a."DirectorySequence" <= @high_water AND (@archived OR NOT a."Archived")
            AND (@search IS NULL OR strpos(lower(a."Reason"), lower(@search)) > 0
                OR strpos(lower(coalesce(p."Name", p."Id"::text)), lower(@search)) > 0)
            """ + Paging("""coalesce(audit.created, a."RecordedAt")""", "a.\"Id\"", filters.Sort);
        object[] arguments = [.. Parameters(filters, water, after, at), .. ScopeParameters(permissions)];
        var rows = await db.Set<AllocationRuleRow>().FromSqlRaw(sql, arguments).AsNoTracking().ToArrayAsync(cancellationToken);
        return await MapAsync(rows, cancellationToken);
    }

    public async Task<AllocationView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<AllocationView>> command, CancellationToken cancellationToken)
    {
        try
        {
            return await commands.ExecuteAsync(actorId, operation, id, key, at, operation == "createAllocationRule" ? 201 : 200,
                authorize, async () =>
                {
                    if (operation == "publishAllocationRule")
                        await db.Database.ExecuteSqlRawAsync("SET CONSTRAINTS calculation.ex_allocation_rule_point_period DEFERRED",
                            cancellationToken);
                    return await command();
                }, cancellationToken);
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.ExclusionViolation
            && e.ConstraintName == "ex_allocation_rule_point_period")
        {
            throw new AccessCommandException("overlappingPeriod", "Published allocation intervals for this point overlap.");
        }
    }

    private async Task<AllocationView[]> MapAsync(AllocationRuleRow[] rows, CancellationToken cancellationToken)
    {
        if (rows.Length == 0) return [];
        var ids = rows.Select(x => x.Id).ToArray();
        var timestamps = await db.Set<AuditEntryRow>().AsNoTracking().Where(x => x.EntityType == nameof(AllocationRule) && ids.Contains(x.EntityId))
            .GroupBy(x => x.EntityId).Select(g => new { Id = g.Key, Created = g.Min(x => x.OccurredAt), Updated = g.Max(x => x.OccurredAt) })
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        return rows.Select(row =>
        {
            var rule = StorageMapper.FromRow(row);
            var time = timestamps.GetValueOrDefault(rule.Id);
            return new AllocationView(rule.Id, rule.Version, rule.PointId, rule.Period.From, rule.Period.To, rule.Method,
                rule.Recipients.Select(x => new AllocationRecipientInput(x.BranchId, x.SpaceId,
                    rule.Method == AllocationMethod.FixedShares ? x.Weight : null)).ToArray(), rule.Reason, rule.Published,
                time?.Created ?? row.RecordedAt, time?.Updated ?? row.RecordedAt, rule.Archived);
        }).ToArray();
    }
}
