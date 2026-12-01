using Energo.Application.Modules.Access;
using Energo.Application.Modules.Calculation;
using Energo.Application.Modules.Registry;
using Energo.Infrastructure.Identity;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;
using static Energo.Infrastructure.Metering.PostgresMeteringPointStore;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Calculation;

internal sealed class PostgresTariffStore(EnergoDbContext db, AccessCommandTransaction commands) : ITariffStore
{
    private static readonly string Projection = BranchAccess + "\n" + """
        SELECT t."Id", t."Version", t."Name", t."Archived",
            (rate.value->>'ResourceId')::uuid AS "ResourceId", (rate.value->>'UnitId')::uuid AS "UnitId",
            rate.value->>'Zone' AS "Zone", (rate.value->>'Price')::numeric AS "Rate",
            (rate.value->>'VatMode')::int AS "VatMode", (rate.value->>'VatRate')::numeric AS "VatRate",
            coalesce(audit.created, t."RecordedAt") AS "CreatedAt", coalesce(audit.updated, t."RecordedAt") AS "UpdatedAt"
        FROM calculation.tariff t
        CROSS JOIN LATERAL (SELECT t."Rates"->0 AS value) rate
        JOIN LATERAL (
            SELECT min(e."OccurredAt") AS created, max(e."OccurredAt") AS updated FROM exchange.audit_entry e
            WHERE e."EntityType" = 'Tariff' AND e."EntityId" = t."Id"
        ) audit ON true
        """;

    private static readonly string AssignedPoints = """
        SELECT 1 FROM calculation.tariff_assignment a
        JOIN metering.metering_point p ON p."Id" = a."PointId"
        """;

    private static readonly string Visible = """
        (@network OR NOT EXISTS (SELECT 1 FROM calculation.tariff_assignment a WHERE a."TariffId" = t."Id")
        OR EXISTS (
        """ + "\n" + AssignedPoints + """ WHERE a."TariffId" = t."Id" AND """ + AllRecipientsVisible + "))";

    public Task<TariffView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken)
    {
        object[] arguments = [Parameter("id", NpgsqlDbType.Uuid, id), Parameter("now", NpgsqlDbType.TimestampTz, at),
            .. ScopeParameters(permissions)];
        var sql = Projection + """ WHERE t."Id" = @id AND """ + Visible;
        return db.Database.SqlQueryRaw<TariffView>(sql, arguments)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM calculation.tariff")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<TariffView>> ListAsync(DirectoryFilters filters, BranchSecurity permissions, long water,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + " WHERE " + Visible + """

            AND t."DirectorySequence" <= @high_water AND (@archived OR NOT t."Archived")
            AND (@search IS NULL OR strpos(lower(t."Name"), lower(@search)) > 0
                OR strpos(lower(rate.value->>'Zone'), lower(@search)) > 0)
            AND ((@branch IS NULL AND @region IS NULL) OR EXISTS (
            """ + "\n" + AssignedPoints + """ WHERE a."TariffId" = t."Id" AND """ + AllRecipientsVisible + " AND " + RecipientFilter + "))"
            + Paging("""coalesce(audit.created, t."RecordedAt")""", "t.\"Id\"", filters.Sort);
        object[] arguments = [.. Parameters(filters, water, after, at), .. ScopeParameters(permissions)];
        return await db.Database.SqlQueryRaw<TariffView>(sql, arguments).ToArrayAsync(cancellationToken);
    }

    public Task<bool> CoversAssignmentsAsync(Guid tariffId, BranchSecurity permissions, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        var sql = BranchAccess + "\nSELECT NOT EXISTS (" + AssignedPoints + """ WHERE a."TariffId" = @id AND NOT (""" + AllRecipientsVisible + """)) AS "Value" """;
        object[] arguments = [Parameter("id", NpgsqlDbType.Uuid, tariffId), Parameter("now", NpgsqlDbType.TimestampTz, at),
            .. ScopeParameters(permissions)];
        return db.Database.SqlQueryRaw<bool>(sql, arguments).SingleAsync(cancellationToken);
    }

    public Task<bool> InUseAsync(Guid id, DateTimeOffset at, CancellationToken cancellationToken) =>
        db.Set<TariffAssignmentRow>().AnyAsync(x => x.TariffId == id && !x.Archived && (x.EffectiveTo == null || x.EffectiveTo > at), cancellationToken);

    public Task<TariffView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<TariffView>> command, CancellationToken cancellationToken) =>
        commands.ExecuteAsync(actorId, operation, id, key, at, operation == "createTariff" ? 201 : 200,
            authorize, command, cancellationToken);
}
