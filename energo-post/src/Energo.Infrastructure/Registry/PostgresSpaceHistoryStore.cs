using Energo.Application.Modules.Access;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Infrastructure.Identity;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;

namespace Energo.Infrastructure.Registry;

internal sealed class PostgresSpaceHistoryStore(EnergoDbContext db, AccessCommandTransaction commands)
    : ISpaceHistoryStore
{
    public Task<long> HighWaterAsync(Guid spaceId, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"""
            SELECT coalesce(max("DirectorySequence"), 0) AS "Value"
            FROM registry.space_history WHERE "SpaceId" = {spaceId}
            """).SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<SpaceHistoryView>> ListAsync(Guid spaceId, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, CancellationToken cancellationToken)
    {
        var sql = """
            SELECT h.* FROM registry.space_history h
            WHERE h."SpaceId" = @parent AND h."DirectorySequence" <= @high_water
              AND (@archived OR NOT h."Archived")
              AND (@search IS NULL OR strpos(lower(h."Reason"), lower(@search)) > 0)
            """ + Paging("h.\"CreatedAt\"", "h.\"Id\"", filters.Sort);
        object[] parameters = [.. Parameters(filters, highWater, after, default), Parameter("parent", NpgsqlDbType.Uuid, spaceId)];
        var rows = await db.Set<SpaceHistoryRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return rows.Select(Map).ToArray();
    }

    public void StageInitial(Guid spaceId, EffectivePeriod period, decimal area, DateTimeOffset at) =>
        db.Set<SpaceHistoryRow>().Add(Build(spaceId, period, area, "Initial space area", at));

    public async Task<SpaceHistoryView> ReplaceAsync(Guid spaceId, EffectivePeriod period, decimal area,
        string reason, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var table = db.Set<SpaceHistoryRow>();
        var affected = await table.Where(x => x.SpaceId == spaceId && !x.Archived
            && (period.To == null || x.EffectiveFrom < period.To) && (x.EffectiveTo == null || x.EffectiveTo > period.From))
            .OrderBy(x => x.EffectiveFrom).ToListAsync(cancellationToken);
        var fragments = new List<SpaceHistoryRow>();
        foreach (var old in affected)
        {
            old.Archived = true;
            old.Version = checked(old.Version + 1);
            old.UpdatedAt = at;
            if (old.EffectiveFrom < period.From)
                fragments.Add(Build(spaceId, new(old.EffectiveFrom, period.From), old.Area, old.Reason, at));
            if (period.To is { } end && (old.EffectiveTo == null || old.EffectiveTo > end))
                fragments.Add(Build(spaceId, new(end, old.EffectiveTo), old.Area, old.Reason, at));
        }

        // Remove prior segments from the active exclusion constraint before inserting their replacements.
        await db.SaveChangesAsync(cancellationToken);
        var replacement = Build(spaceId, period, area, reason, at);
        table.AddRange(fragments);
        table.Add(replacement);
        return Map(replacement);
    }

    public async Task<SpaceHistoryView> ExecuteAsync(Guid actorId, Guid spaceId, AccessCommandKey key, DateTimeOffset now,
        Func<Task> authorize, Func<Task<SpaceHistoryView>> command, CancellationToken cancellationToken)
    {
        try
        {
            return await commands.ExecuteAsync(actorId, "addSpaceHistory", spaceId, key, now, 201, authorize, command,
                cancellationToken, resourcePath: $"{spaceId:D}/history");
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.ExclusionViolation, ConstraintName: "ex_space_history_active_period" })
        {
            throw new AccessCommandException("overlappingPeriod", "Active space history periods overlap.");
        }
    }

    private static SpaceHistoryRow Build(Guid spaceId, EffectivePeriod period, decimal area,
        string reason, DateTimeOffset at) =>
        new()
        {
            Id = Guid.NewGuid(), SpaceId = spaceId,
            EffectiveFrom = period.From, EffectiveTo = period.To, Area = area,
            Reason = reason, Version = 1, CreatedAt = at, UpdatedAt = at
        };

    private static SpaceHistoryView Map(SpaceHistoryRow row) =>
        new(row.Id, row.Version, row.EffectiveFrom, row.EffectiveTo, row.Area, row.Reason, row.CreatedAt, row.UpdatedAt, row.Archived);
}
