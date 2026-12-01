using System.Text.Json;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Calculation;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Exchange;
using Energo.Domain.Modules.Metering;
using Energo.Infrastructure.Identity;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;
using static Energo.Infrastructure.Metering.PostgresMeteringPointStore;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Calculation;

internal sealed class PostgresCalculationRunStore(EnergoDbContext db, AccessCommandTransaction commands) : ICalculationRunStore
{
    public Task<T> ExecuteCommandAsync<T>(Guid actorId, string operation, Guid? target, AccessCommandKey key, DateTimeOffset at,
        int status, Func<Task> authorize, Func<Task<T>> execute, CancellationToken cancellationToken) =>
        commands.ExecuteAsync(actorId, operation, target, key, at, status, authorize, execute, cancellationToken);

    public async Task<T> ExecuteLockedAsync<T>(Func<Task<T>> execute, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockWritesAsync(cancellationToken);
        var result = await execute();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public Task LockWritesAsync(CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Calculation transitions require the active transaction.");
        return AccessCommandTransaction.LockAdministrationAsync(db, cancellationToken);
    }

    public Task<Guid[]> VisibleBranchesAsync(Guid[] branchIds, BranchSecurity permissions, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        var sql = """SELECT b."Id" AS "Value" """ + "\n" + From + " WHERE " + Visible + """

            AND (cardinality(@branches) = 0 OR b."Id" = ANY(@branches))
            ORDER BY b."Id"
            """;
        return db.Database.SqlQueryRaw<Guid>(sql, [Parameter("branches", NpgsqlDbType.Array | NpgsqlDbType.Uuid, branchIds),
            Parameter("now", NpgsqlDbType.TimestampTz, at), .. ScopeParameters(permissions)]).ToArrayAsync(cancellationToken);
    }

    public async Task<CalculationRun?> FindAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var row = await db.Set<CalculationRunRow>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == jobId, cancellationToken);
        return row is null ? null : Map(row);
    }

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM calculation.calculation_run")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<CalculationJobView>> ListAsync(Guid actorId, BranchSecurity grants, DirectoryFilters filters,
        long water, DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = BranchAccess + "\n" + """
            SELECT j."Id", j."Version", j."State", j."Progress",
                (j."CanCancel" AND r."TargetPointId" IS NULL AND j."State" IN (0, 1)) AS "Cancellable",
                j."ResultId", j."ErrorCode", r."CreatedAt", r."CompletedAt"
            FROM calculation.calculation_run r JOIN exchange.background_job j ON r."Id" = j."Id"
            WHERE j."SubjectId" = @subject AND r."DirectorySequence" <= @high_water AND (@archived OR NOT j."Archived")
              AND NOT EXISTS (
                SELECT 1 FROM unnest(r."BranchIds") AS requested(id)
                WHERE NOT EXISTS (SELECT 1 FROM branch_access a WHERE a."Id" = requested.id)
              )
              AND EXISTS (
                SELECT 1 FROM branch_access a WHERE a."Id" = ANY(r."BranchIds") AND (@branch IS NULL OR a."Id" = @branch)
                     AND (@region IS NULL OR a.region = @region)
              )
              AND (@search IS NULL OR strpos('calculation', lower(@search)) > 0 OR strpos(j."Id"::text, lower(@search)) > 0)
            """ + Paging("r.\"CreatedAt\"", "j.\"Id\"", filters.Sort);
        object[] parameters =
        [
            Parameter("subject", NpgsqlDbType.Uuid, actorId), .. Parameters(filters, water, after, at), .. ScopeParameters(grants)
        ];
        return await db.Database.SqlQueryRaw<CalculationJobView>(sql, parameters).ToListAsync(cancellationToken);
    }

    public async Task<CalculationAnalysis> ReadResultAsync(CalculationRun run, CancellationToken cancellationToken)
    {
        var record = await db.Set<CalculationRunRow>().AsNoTracking().SingleAsync(x => x.Id == run.JobId, cancellationToken);
        if (record.AnalysisJson is { } json)
            return JsonSerializer.Deserialize<CalculationAnalysis>(json)!;

        // Earlier completed runs kept the measured rows and their provenance but had no saved analytic summary.
        var stored = await db.Set<ConsumptionLineRow>().AsNoTracking().Where(x => x.RunId == run.JobId).ToListAsync(cancellationToken);
        var projected = new ConsumptionProjectionResult(stored.Select(x => new ConsumptionLineDraft(x.PointId, x.BranchId,
            x.RegionId, x.ResourceId, x.UnitId, x.Zone, new(x.From, x.To), x.Volume,
            x.Net is { } net && x.Vat is { } vat ? new MoneyBreakdown(net, vat) : null,
            x.TariffId, x.AllocationRuleId, x.ObservationIds, x.EstimatedShare, x.IncludedInTotals)).ToArray(),
            record.Coverage.Select(x => new ConsumptionCoverage(x.PointId, x.ResourceId, x.BranchIds, x.Zone,
                x.ExpectedTicks, x.CoveredTicks, x.TariffTicks, x.EstimatedVolume, x.Volume, x.EstimatedTicks, x.Reasons)).ToArray());
        var resourceIds = record.Coverage.Select(x => x.ResourceId).Distinct().ToArray();
        var resources = await db.Set<ResourceDefinitionRow>().AsNoTracking().Where(x => resourceIds.Contains(x.Id)).ToListAsync(cancellationToken);
        var branchVersions = record.Inputs.Where(x => x.Type == "branch").ToDictionary(x => x.Id, x => x.Version);
        var branchIds = branchVersions.Keys.ToArray();
        var candidates = await db.Set<BranchRow>().AsNoTracking().Where(x => branchIds.Contains(x.Id)).ToListAsync(cancellationToken);
        var branches = candidates.Where(x => x.Version == branchVersions[x.Id]).Select(StorageMapper.FromRow).ToArray();
        var inputs = new CalculationInputs(run.InputVersion!, branches, [], [], [], [], [], [], [], [],
            resources.Select(StorageMapper.FromRow).ToArray(), []);
        return CalculationAnalysis.Build(run, inputs, projected, run.CompletedAt!.Value);
    }

    public Task<Guid[]> ExpiredRunsAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<Guid>($"""
            SELECT j."Id" AS "Value" FROM exchange.background_job j
            JOIN calculation.calculation_run r ON r."Id" = j."Id"
            WHERE j."State" IN ({(int)JobState.Queued}, {(int)JobState.Running})
                AND EXISTS (
                    SELECT 1 FROM exchange.outbox_messages e
                    WHERE e."Type" = {CalculationRuns.StartedEvent} AND e."FailedAt" IS NOT NULL
                        AND e."Payload"->>'AggregateId' = j."Id"::text
                )
            ORDER BY r."DirectorySequence" LIMIT 20
            """).ToArrayAsync(cancellationToken);

    public Task<DateTimeOffset?> ObservedThroughAsync(Guid pointId, string? zone, CancellationToken cancellationToken)
    {
        var filterZone = zone ?? "";
        return db.Database.SqlQuery<DateTimeOffset?>($"""
            SELECT greatest(
                (SELECT max(v."AcceptedTo") FROM metering.period_observation v
                 WHERE v."OwnerId" = {pointId} AND v."Kind" = {(int)PeriodObservationKind.ResourceVolume} AND NOT v."Archived"
                   AND ({filterZone} = '' OR coalesce(v."AcceptedZone", 'total') = {filterZone})),
                (SELECT max(r."AcceptedAt") FROM metering.reading r JOIN metering.installation i ON i."Id" = r."InstallationId"
                 WHERE i."PointId" = {pointId} AND NOT i."Archived" AND NOT r."Archived"
                   AND ({filterZone} = '' OR EXISTS (SELECT 1 FROM jsonb_array_elements(i."Registers") register
                       WHERE (register->>'Id')::uuid = r."RegisterId" AND register->>'Zone' = {filterZone}))),
                (SELECT max(i."EffectiveTo") FROM metering.installation i WHERE i."PointId" = {pointId} AND NOT i."Archived"
                   AND ({filterZone} = '' OR EXISTS (SELECT 1 FROM jsonb_array_elements(i."Registers") register
                       WHERE register->>'Zone' = {filterZone}))),
                (SELECT max(l."To") FROM calculation.consumption_line l
                 WHERE l."PointId" = {pointId} AND ({filterZone} = '' OR l."Zone" = {filterZone}))
            ) AS "Value"
            """).SingleAsync(cancellationToken);
    }

    public async Task<Period> EnclosePublishedLinesAsync(Guid pointId, Period period, string[]? zones, CancellationToken cancellationToken)
    {
        var from = period.From;
        var to = period.To;
        var zoneFilter = zones ?? [];
        // A new publication replaces all intersecting old lines, so it must retain any remainder of those lines.
        while (true)
        {
            var sql = """
                SELECT least(min(l."From"), @start) AS "From", greatest(max(l."To"), @end) AS "To"
                FROM calculation.consumption_line l
                JOIN calculation.calculation_run r ON r."Id" = l."RunId"
                WHERE l."PointId" = @point AND l."From" < @end AND l."To" > @start
                  AND (l."From" < @start OR l."To" > @end)
                  AND (cardinality(@zones) = 0 OR l."Zone" = ANY(@zones))
                  AND NOT EXISTS (
                      SELECT 1 FROM calculation.calculation_run newer
                      WHERE
                """ + "\n" + PostgresPublishedConsumptionStore.SupersedesLine + "\n" + """
                  )
                """;
            var edges = await db.Database.SqlQueryRaw<PublicationEdges>(sql,
                Parameter("point", NpgsqlDbType.Uuid, pointId), Parameter("start", NpgsqlDbType.TimestampTz, from),
                Parameter("end", NpgsqlDbType.TimestampTz, to), Parameter("zones", NpgsqlDbType.Array | NpgsqlDbType.Text, zoneFilter))
                .SingleAsync(cancellationToken);
            if (edges.From == from && edges.To == to) return new(from, to);
            (from, to) = (edges.From, edges.To);
        }
    }

    private sealed record PublicationEdges(DateTimeOffset From, DateTimeOffset To);

    public void Stage(CalculationRun run) => db.Set<CalculationRunRow>().Add(new()
    {
        Id = run.JobId, BranchIds = run.BranchIds, From = run.Period.From, To = run.Period.To,
        IntegrationTokenId = run.IntegrationTokenId, CreatedAt = run.CreatedAt, TargetPointId = run.TargetPointId, TargetZones = run.TargetZones
    });

    public async Task<IReadOnlyList<CalculationRun>> QueuedForPointAsync(Guid pointId, Guid subject, CancellationToken cancellationToken)
    {
        var rows = await (from run in db.Set<CalculationRunRow>().AsNoTracking()
                          join job in db.Set<BackgroundJobRow>().AsNoTracking() on run.Id equals job.Id
                          where run.TargetPointId == pointId && job.SubjectId == subject && job.State == (int)JobState.Queued
                          select run).ToListAsync(cancellationToken);
        return rows.Select(Map).ToArray();
    }

    public async Task UpdateTargetAsync(Guid jobId, Period period, string[]? zones, CancellationToken cancellationToken)
    {
        var row = await RequireTrackedRunAsync(jobId, cancellationToken);
        row.From = period.From;
        row.To = period.To;
        row.TargetZones = zones;
    }

    public async Task StageCompletionAsync(Guid jobId, DateTimeOffset completedAt, CancellationToken cancellationToken)
    {
        var row = await RequireTrackedRunAsync(jobId, cancellationToken);
        row.CompletedAt = completedAt;
    }

    public async Task StagePublicationAsync(Guid jobId, DateTimeOffset completedAt, CalculationInputs inputs,
        ConsumptionProjectionResult result, CalculationAnalysis analysis, CancellationToken cancellationToken)
    {
        var run = await db.Set<CalculationRunRow>().SingleAsync(x => x.Id == jobId, cancellationToken);
        run.CompletedAt = completedAt;
        run.InputVersion = inputs.InputVersion;
        run.PublicationSequence = await db.Database.SqlQuery<long>($"SELECT nextval('access.directory_sequence') AS \"Value\"")
            .SingleAsync(cancellationToken);
        run.AnalysisJson = JsonSerializer.Serialize(analysis);
        run.Inputs =
        [
            .. References("branch", inputs.Branches), .. References("space", inputs.Spaces),
            .. References("meteringPoint", inputs.Points), .. References("installation", inputs.Installations),
            .. inputs.Readings.Select(x => new CalculationInputReferenceData("reading", x.Id, null, x.Active!.Id ?? x.Id)),
            .. inputs.Volumes.Select(x => new CalculationInputReferenceData("periodVolume", x.Id, null, x.Active!.Id ?? x.Id)),
            .. inputs.Attendance.Select(x => new CalculationInputReferenceData("attendance", x.Id, null, x.Current.Observation.Id)),
            .. References("tariffAssignment", inputs.TariffAssignments), .. References("tariff", inputs.Tariffs),
            .. References("allocationRule", inputs.Allocations), .. References("resource", inputs.Resources),
            .. References("unit", inputs.Units)
        ];
        run.Coverage = result.Coverage.Select(x => new ConsumptionCoverageData(x.PointId, x.ResourceId, x.BranchIds.ToArray(), x.Zone,
            x.ExpectedTicks, x.CoveredTicks, x.TariffTicks, x.EstimatedVolume, x.Volume, x.EstimatedTicks, x.Reasons.ToArray())).ToList();
        db.Set<ConsumptionLineRow>().AddRange(result.Lines.Select(x => new ConsumptionLineRow
        {
            Id = Guid.NewGuid(), RunId = jobId, PointId = x.PointId, BranchId = x.BranchId, RegionId = x.RegionId,
            ResourceId = x.ResourceId, UnitId = x.UnitId, Zone = x.Zone, From = x.Period.From, To = x.Period.To, Volume = x.Volume,
            Net = x.Cost?.Net, Vat = x.Cost?.Vat, TariffId = x.TariffId, AllocationRuleId = x.AllocationRuleId,
            ObservationIds = x.ObservationIds.ToArray(), EstimatedShare = x.EstimatedShare, IncludedInTotals = x.IncludedInTotals
        }));
    }

    private static IEnumerable<CalculationInputReferenceData> References(string type, IEnumerable<AggregateRoot> inputs) =>
        inputs.Select(x => new CalculationInputReferenceData(type, x.Id, x.Version, null));

    private async Task<CalculationRunRow> RequireTrackedRunAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Set<CalculationRunRow>().FindAsync([id], cancellationToken) ?? throw new InvalidOperationException("Calculation run not found.");

    private static CalculationRun Map(CalculationRunRow row) => new(row.Id, row.BranchIds, new(row.From, row.To),
        row.IntegrationTokenId, row.CreatedAt, row.CompletedAt, row.InputVersion, row.TargetPointId, row.TargetZones);
}
