using Energo.Application.Modules.Access;
using Energo.Application.Modules.Calculation;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Infrastructure.Identity;
using Energo.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;
using static Energo.Infrastructure.Metering.PostgresMeteringPointStore;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Calculation;

internal sealed class PostgresTariffAssignmentStore(EnergoDbContext db, AccessCommandTransaction commands) : ITariffAssignmentStore
{
    private static readonly string Projection = BranchAccess + "\n" + """
        SELECT a."Id", a."Version", a."PointId", a."TariffId", a."Zone", a."EffectiveFrom" AS "From",
            a."EffectiveTo" AS "To", a."Reason", a."Archived",
            coalesce(audit.created, a."RecordedAt") AS "CreatedAt", coalesce(audit.updated, a."RecordedAt") AS "UpdatedAt"
        FROM calculation.tariff_assignment a
        JOIN metering.metering_point p ON p."Id" = a."PointId"
        JOIN calculation.tariff t ON t."Id" = a."TariffId"
        LEFT JOIN LATERAL (
            SELECT min(e."OccurredAt") AS created, max(e."OccurredAt") AS updated FROM exchange.audit_entry e
            WHERE e."EntityType" = 'TariffAssignmentRevision' AND e."EntityId" = a."Id"
        ) audit ON true
        """;

    public Task<TariffAssignmentView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        var sql = Projection + """ WHERE a."Id" = @id AND """ + AllRecipientsVisible;
        object[] parameters = [Parameter("id", NpgsqlDbType.Uuid, id), Parameter("now", NpgsqlDbType.TimestampTz, at),
            .. ScopeParameters(permissions)];
        return db.Database.SqlQueryRaw<TariffAssignmentView>(sql, parameters).SingleOrDefaultAsync(cancellationToken);
    }

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM calculation.tariff_assignment")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<TariffAssignmentView>> ListAsync(DirectoryFilters filters, BranchSecurity permissions, long water,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + " WHERE " + AllRecipientsVisible + " AND " + RecipientFilter + """

            AND a."DirectorySequence" <= @high_water AND (@archived OR NOT a."Archived")
            AND (@search IS NULL OR strpos(lower(a."Zone"), lower(@search)) > 0
                OR strpos(lower(a."Reason"), lower(@search)) > 0 OR strpos(lower(t."Name"), lower(@search)) > 0)
            """ + Paging("""coalesce(audit.created, a."RecordedAt")""", "a.\"Id\"", filters.Sort);
        object[] arguments = [.. Parameters(filters, water, after, at), .. ScopeParameters(permissions)];
        return await db.Database.SqlQueryRaw<TariffAssignmentView>(sql, arguments).ToArrayAsync(cancellationToken);
    }

    public Task<bool> ZoneCompatibleAsync(Guid pointId, string zone, EffectivePeriod period, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<bool>($"""
            WITH zones AS (
                SELECT register->>'Zone' AS zone FROM metering.installation i
                CROSS JOIN LATERAL jsonb_array_elements(i."Registers") register
                WHERE i."PointId" = {pointId} AND NOT i."Archived"
                  AND tstzrange(i."EffectiveFrom", i."EffectiveTo", '[)') && tstzrange({period.From}, {period.To}, '[)')
                UNION
                SELECT "AcceptedZone" FROM metering.period_observation v
                WHERE v."OwnerId" = {pointId} AND v."Kind" = 0 AND NOT v."Archived" AND v."AcceptedFrom" IS NOT NULL
                  AND tstzrange(v."AcceptedFrom", v."AcceptedTo", '[)') && tstzrange({period.From}, {period.To}, '[)')
            )
            SELECT (NOT EXISTS (SELECT 1 FROM zones) OR EXISTS (SELECT 1 FROM zones WHERE zone = {zone})) AS "Value"
            """).SingleAsync(cancellationToken);

    public async Task<TariffAssignmentView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key,
        DateTimeOffset at, Func<Task> authorize, Func<Task<TariffAssignmentView>> command, CancellationToken cancellationToken)
    {
        try
        {
            return await commands.ExecuteAsync(actorId, operation, id, key, at, operation == "createTariffAssignment" ? 201 : 200,
                authorize, async () =>
                {
                    if (operation == "correctTariffAssignment")
                        await db.Database.ExecuteSqlRawAsync("SET CONSTRAINTS calculation.ex_tariff_assignment_point_zone_period DEFERRED",
                            cancellationToken);
                    return await command();
                }, cancellationToken);
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.ExclusionViolation
            && e.ConstraintName == "ex_tariff_assignment_point_zone_period")
        {
            throw new AccessCommandException("overlappingPeriod", "Active tariff assignments for this point and zone overlap.");
        }
    }
}
