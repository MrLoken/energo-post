using Energo.Application.Modules.Access;
using Energo.Application.Modules.Metering;
using Energo.Domain.Common;
using Energo.Domain.Modules.Metering;
using Energo.Infrastructure.Identity;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;

namespace Energo.Infrastructure.Metering;

internal sealed class PostgresSourceRuleStore(EnergoDbContext db, AccessCommandTransaction commands)
    : ISourceRuleStore
{
    public Task<long> HighWaterAsync(Guid pointId, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"""
            SELECT coalesce(max("DirectorySequence"), 0) AS "Value"
            FROM metering.source_rule WHERE "PointId" = {pointId}
            """).SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<SourceRuleView>> ListAsync(Guid pointId, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, CancellationToken cancellationToken)
    {
        var sql = """
            SELECT h.* FROM metering.source_rule h
            WHERE h."PointId" = @parent AND h."DirectorySequence" <= @high_water
              AND (@archived OR NOT h."Archived")
              AND (@search IS NULL OR strpos(lower(h."Reason"), lower(@search)) > 0
                  OR strpos(CASE h."Source" WHEN 0 THEN 'registers' ELSE 'periodvolumes' END, lower(@search)) > 0)
            """ + Paging("h.\"CreatedAt\"", "h.\"Id\"", filters.Sort);
        object[] parameters = [.. Parameters(filters, highWater, after, default), Parameter("parent", NpgsqlDbType.Uuid, pointId)];
        var rows = await db.Set<SourceRuleRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return rows.Select(Map).ToArray();
    }

    public void StageInitial(Guid pointId, EffectivePeriod period, PrimarySource source, DateTimeOffset at) =>
        db.Set<SourceRuleRow>().Add(Build(pointId, period, (int)source, "Initial primary source", at));

    public async Task<SourceRuleView> ReplaceAsync(Guid pointId, EffectivePeriod period, PrimarySource source,
        string reason, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var table = db.Set<SourceRuleRow>();
        var affected = await table.Where(x => x.PointId == pointId && !x.Archived
            && (period.To == null || x.EffectiveFrom < period.To) && (x.EffectiveTo == null || x.EffectiveTo > period.From))
            .OrderBy(x => x.EffectiveFrom).ToListAsync(cancellationToken);
        var fragments = new List<SourceRuleRow>();
        foreach (var old in affected)
        {
            old.Archived = true;
            old.Version = checked(old.Version + 1);
            old.UpdatedAt = at;
            if (old.EffectiveFrom < period.From)
                fragments.Add(Build(pointId, new(old.EffectiveFrom, period.From), old.Source, old.Reason, at));
            if (period.To is { } end && (old.EffectiveTo == null || old.EffectiveTo > end))
                fragments.Add(Build(pointId, new(end, old.EffectiveTo), old.Source, old.Reason, at));
        }

        // Remove prior segments from the active exclusion constraint before inserting their replacements.
        await db.SaveChangesAsync(cancellationToken);
        var replacement = Build(pointId, period, (int)source, reason, at);
        table.AddRange(fragments);
        table.Add(replacement);
        return Map(replacement);
    }

    public async Task<SourceRuleView> ExecuteAsync(Guid actorId, Guid pointId, AccessCommandKey key, DateTimeOffset now,
        Func<Task> authorize, Func<Task<SourceRuleView>> command, CancellationToken cancellationToken)
    {
        try
        {
            return await commands.ExecuteAsync(actorId, "createSourceRule", pointId, key, now, 201, authorize, command,
                cancellationToken, resourcePath: $"{pointId:D}/source-rules");
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.ExclusionViolation, ConstraintName: "ex_source_rule_active_period" })
        {
            throw new AccessCommandException("overlappingPeriod", "Active source rules overlap.");
        }
    }

    private static SourceRuleRow Build(Guid pointId, EffectivePeriod period, int source,
        string reason, DateTimeOffset at) =>
        new()
        {
            Id = Guid.NewGuid(), PointId = pointId, Source = source,
            EffectiveFrom = period.From, EffectiveTo = period.To,
            Reason = reason, Version = 1, CreatedAt = at, UpdatedAt = at
        };

    private static SourceRuleView Map(SourceRuleRow row) =>
        new(row.Id, row.Version, row.EffectiveFrom, row.EffectiveTo, Rules.EnumValue((PrimarySource)row.Source),
            row.Reason, row.CreatedAt, row.UpdatedAt, row.Archived);
}
