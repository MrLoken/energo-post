using Energo.Application.Modules.Access;
using Energo.Application.Modules.Calculation;
using Energo.Application.Modules.Registry;
using Energo.Persistence;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;
using static Energo.Infrastructure.Metering.PostgresMeteringPointStore;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Calculation;

internal sealed class PostgresPublishedConsumptionStore(EnergoDbContext db) : IPublishedConsumptionStore
{
    internal const string SupersedesLine = """
        newer."PublicationSequence" > r."PublicationSequence"
        AND l."BranchId" = ANY(newer."BranchIds")
        AND (newer."TargetZones" IS NULL OR l."Zone" = ANY(newer."TargetZones"))
        AND newer."From" < l."To" AND newer."To" > l."From"
        AND newer."Inputs" @> jsonb_build_array(jsonb_build_object('Type', 'meteringPoint', 'Id', l."PointId"::text))
        """;

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"PublicationSequence\"), 0) AS \"Value\" FROM calculation.calculation_run")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<PublishedConsumptionLine>> ListAsync(ConsumptionFilters filters, BranchSecurity permissions,
        long water, DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = BranchAccess + "\n" + """
            SELECT l."Id", l."PointId", l."BranchId", l."ResourceId", l."UnitId", l."Zone", l."From", l."To", l."Volume",
                l."Net", l."Vat", l."TariffId", l."AllocationRuleId", l."ObservationIds", l."EstimatedShare", r."InputVersion",
                r."CompletedAt" AS "PublishedAt",
                CASE WHEN @input_version IS NOT NULL THEN 'fresh' WHEN EXISTS (
                    SELECT 1 FROM calculation.calculation_run active
                    WHERE active."CompletedAt" IS NULL AND active."DirectorySequence" > r."DirectorySequence"
                        AND l."BranchId" = ANY(active."BranchIds") AND active."From" < l."To" AND active."To" > l."From"
                        AND (active."TargetPointId" IS NULL OR active."TargetPointId" = l."PointId")
                        AND (active."TargetZones" IS NULL OR l."Zone" = ANY(active."TargetZones"))
                ) THEN 'calculating' WHEN EXISTS (
                    SELECT 1 FROM exchange.outbox_messages event
                    WHERE event."Type" = @invalidation_type AND event."ProcessedAt" IS NULL AND event."OccurredAt" > r."CompletedAt"
                        AND event."Payload"->>'PointId' = l."PointId"::text
                        AND (event."Payload"->>'RegisterId' IS NOT NULL
                            OR EXISTS (
                                SELECT 1 FROM (VALUES (event."Payload"->'AllocationPeriod'), (event."Payload"->'SourcePeriod'),
                                    (event."Payload"->'Coefficient'->'Period')) AS changed(period)
                                WHERE (changed.period->>'From')::timestamptz < l."To"
                                    AND ((changed.period->>'To')::timestamptz IS NULL OR (changed.period->>'To')::timestamptz > l."From")
                            )
                            OR (event."Payload"->'TariffAssignment'->>'Zone' = l."Zone"
                                AND (event."Payload"->'TariffAssignment'->'Period'->>'From')::timestamptz < l."To"
                                AND ((event."Payload"->'TariffAssignment'->'Period'->>'To')::timestamptz IS NULL
                                    OR (event."Payload"->'TariffAssignment'->'Period'->>'To')::timestamptz > l."From"))
                            OR EXISTS (
                            SELECT 1 FROM jsonb_array_elements(event."Payload"->'Periods') AS touched(period)
                            WHERE (touched.period->>'From')::timestamptz < l."To"
                                AND (touched.period->>'To')::timestamptz > l."From"
                        ))
                ) THEN 'stale' ELSE 'fresh' END AS "State"
            FROM calculation.consumption_line l
            JOIN calculation.calculation_run r ON r."Id" = l."RunId"
            JOIN metering.metering_point p ON p."Id" = l."PointId"
            JOIN registry.branch b ON b."Id" = l."BranchId"
            JOIN branch_access a ON a."Id" = l."BranchId"
            JOIN customization.resource_definition resource ON resource."Id" = l."ResourceId"
            WHERE
            """ + "\n" + AllRecipientsVisible + "\n" + """
              AND r."PublicationSequence" <= @high_water
              AND (@archived OR (NOT p."Archived" AND NOT b."Archived"))
              AND (@branch IS NULL OR l."BranchId" = @branch)
              AND (@region IS NULL OR l."RegionId" = @region)
              AND (@from IS NULL OR l."To" > @from) AND (@to IS NULL OR l."From" < @to)
              AND (@point IS NULL OR l."PointId" = @point)
              AND (@resource IS NULL OR l."ResourceId" = @resource)
              AND (@input_version IS NULL OR r."InputVersion" = @input_version)
              AND (@search IS NULL OR strpos(lower(l."Zone"), lower(@search)) > 0
                  OR strpos(lower(coalesce(p."Name", '')), lower(@search)) > 0
                  OR strpos(lower(b."Name"), lower(@search)) > 0 OR strpos(lower(b."Code"), lower(@search)) > 0
                  OR strpos(lower(resource."Code"), lower(@search)) > 0 OR strpos(lower(resource."DisplayName"), lower(@search)) > 0)
              AND NOT EXISTS (
                SELECT 1 FROM calculation.calculation_run newer
                WHERE
            """ + "\n" + SupersedesLine + "\n" + """
                  AND newer."PublicationSequence" <= @high_water
                  AND (@input_version IS NULL OR newer."InputVersion" = @input_version)
                  AND (@from IS NULL OR newer."To" > @from) AND (@to IS NULL OR newer."From" < @to)
              )
            """ + Paging("r.\"CompletedAt\"", "l.\"Id\"", filters.Directory.Sort);
        object[] parameters =
        [
            .. Parameters(filters.Directory, water, after, at), .. ScopeParameters(permissions),
            Parameter("from", NpgsqlDbType.TimestampTz, filters.From), Parameter("to", NpgsqlDbType.TimestampTz, filters.To),
            Parameter("point", NpgsqlDbType.Uuid, filters.PointId), Parameter("resource", NpgsqlDbType.Uuid, filters.ResourceId),
            Parameter("input_version", NpgsqlDbType.Text, filters.InputVersion),
            Parameter("invalidation_type", NpgsqlDbType.Text, CalculationInvalidations.EventType)
        ];
        return await db.Database.SqlQueryRaw<PublishedConsumptionLine>(sql, parameters).ToListAsync(cancellationToken);
    }
}
