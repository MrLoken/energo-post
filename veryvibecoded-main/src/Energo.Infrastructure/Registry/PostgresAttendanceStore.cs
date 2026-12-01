using Energo.Application.Modules.Access;
using Energo.Application.Modules.Registry;
using Energo.Domain.Modules.Registry;
using Energo.Infrastructure.Identity;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Registry;

internal sealed class PostgresAttendanceStore(EnergoDbContext db, AccessCommandTransaction commands) : IAttendanceStore
{
    private static readonly string Projection = "SELECT s.* " + From + """ JOIN registry.occupancy s ON s."BranchId" = b."Id" """;

    public async Task<AttendanceView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + """ WHERE s."Id" = @id AND """ + Visible;
        object[] parameters = [Parameter("id", NpgsqlDbType.Uuid, id), Parameter("now", NpgsqlDbType.TimestampTz, at),
            .. ScopeParameters(permissions)];
        var rows = await db.Set<AttendanceRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return rows.Select(Map).SingleOrDefault();
    }

    public Task<long> HighWaterAsync(CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM registry.occupancy")
            .SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<AttendanceView>> ListAsync(BranchSecurity permissions, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = Projection + """
            WHERE
            """ + Visible + """

              AND s."DirectorySequence" <= @high_water AND (@archived OR NOT s."Archived")
              AND (@branch IS NULL OR s."BranchId" = @branch)
              AND (@region IS NULL OR location.region = @region)
              AND (@search IS NULL OR strpos(lower(b."Name"), lower(@search)) > 0
                   OR strpos(lower(b."Code"), lower(@search)) > 0)
            """ + Paging("s.\"CreatedAt\"", "s.\"Id\"", filters.Sort);
        object[] parameters = [.. Parameters(filters, highWater, after, at), .. ScopeParameters(permissions)];
        var rows = await db.Set<AttendanceRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return rows.Select(Map).ToArray();
    }

    public async Task StageExternalIdsAsync(Guid id, AttendanceExternalId[] ids, CancellationToken cancellationToken)
    {
        if (ids.Length == 0) return;
        var sources = ids.Select(x => x.Source).Distinct().ToArray();
        var values = ids.Select(x => x.Value).Distinct().ToArray();
        var set = db.Set<ExternalIdentifierRow>();
        var existing = await set.AsNoTracking().Where(x => x.EntityType == nameof(Attendance)
            && sources.Contains(x.Source) && values.Contains(x.ExternalValue)).ToListAsync(cancellationToken);
        var byKey = existing.ToDictionary(x => (x.Source, x.ExternalValue));
        foreach (var alias in ids)
        {
            if (byKey.TryGetValue((alias.Source, alias.Value), out var row))
            {
                if (row.EntityId != id) throw DuplicateAlias();
            }
            else
                set.Add(new() { Source = alias.Source, EntityType = nameof(Attendance), ExternalValue = alias.Value, EntityId = id });
        }
    }

    public async Task<AttendanceView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<AttendanceView>> command, CancellationToken cancellationToken)
    {
        try
        {
            return await commands.ExecuteAsync(actorId, operation, id, key, at, operation == "createOccupancy" ? 201 : 200,
                authorize, command, cancellationToken);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.ExclusionViolation, ConstraintName: "ex_occupancy_active_period" })
        {
            throw new AccessCommandException("overlappingPeriod", "Active attendance periods overlap.");
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "PK_external_identifier" })
        {
            throw DuplicateAlias();
        }
    }

    private static AttendanceView Map(AttendanceRow row)
    {
        var current = row.Revisions[^1];
        var prior = row.Revisions.Count > 1 ? row.Revisions[^2].Id : (Guid?)null;
        return new(row.Id, row.Version, row.BranchId, current.From, current.To, current.Visitors,
            current.Source, current.Estimated, current.ExternalIds.Select(x => new AttendanceExternalId(x.Source, x.Value)).ToArray(),
            row.CreatedAt, current.CreatedAt, row.Archived,
            new(row.Revisions.Count, prior, current.Reason, current.CreatedAt, current.Author));
    }

    private static AccessCommandException DuplicateAlias() =>
        new("duplicateObservation", "The external identifier is already used by another attendance observation.");
}
