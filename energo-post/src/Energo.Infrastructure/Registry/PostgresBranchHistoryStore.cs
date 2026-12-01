using Energo.Application.Modules.Access;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Registry;
using Energo.Infrastructure.Identity;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;

namespace Energo.Infrastructure.Registry;

internal sealed class PostgresBranchHistoryStore(EnergoDbContext db, AccessCommandTransaction commands)
    : IBranchHistoryStore
{
    public Task<long> HighWaterAsync(Guid branchId, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"""
            SELECT coalesce(max("DirectorySequence"), 0) AS "Value"
            FROM registry.branch_history WHERE "BranchId" = {branchId}
            """).SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<BranchHistoryView>> ListAsync(Guid branchId, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, CancellationToken cancellationToken)
    {
        var sql = """
            SELECT h.* FROM registry.branch_history h
            WHERE h."BranchId" = @parent AND h."DirectorySequence" <= @high_water
              AND (@archived OR NOT h."Archived")
              AND (@region IS NULL OR h."RegionId" = @region)
              AND (@search IS NULL OR strpos(lower(h."Reason"), lower(@search)) > 0)
            """ + Paging("h.\"CreatedAt\"", "h.\"Id\"", filters.Sort);
        object[] parameters = [.. Parameters(filters, highWater, after, default), Parameter("parent", NpgsqlDbType.Uuid, branchId)];
        var rows = await db.Set<BranchHistoryRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return rows.Select(Map).ToArray();
    }

    public void StageInitial(Guid branchId, EffectivePeriod period, BranchParameters parameters, DateTimeOffset at) =>
        db.Set<BranchHistoryRow>().Add(Build(branchId, period, StorageMapper.ToData(parameters), "Initial branch parameters", at));

    public async Task<BranchHistoryView> ReplaceAsync(Guid branchId, EffectivePeriod period, BranchParameters parameters,
        string reason, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var table = db.Set<BranchHistoryRow>();
        var affected = await table.Where(x => x.BranchId == branchId && !x.Archived
            && (period.To == null || x.EffectiveFrom < period.To) && (x.EffectiveTo == null || x.EffectiveTo > period.From))
            .OrderBy(x => x.EffectiveFrom).ToListAsync(cancellationToken);
        var fragments = new List<BranchHistoryRow>();
        foreach (var old in affected)
        {
            old.Archived = true;
            old.Version = checked(old.Version + 1);
            old.UpdatedAt = at;
            if (old.EffectiveFrom < period.From)
                fragments.Add(Build(branchId, new(old.EffectiveFrom, period.From), old.Parameters, old.Reason, at));
            if (period.To is { } end && (old.EffectiveTo == null || old.EffectiveTo > end))
                fragments.Add(Build(branchId, new(end, old.EffectiveTo), old.Parameters, old.Reason, at));
        }

        // Remove prior segments from the active exclusion constraint before inserting their replacements.
        await db.SaveChangesAsync(cancellationToken);
        var replacement = Build(branchId, period, StorageMapper.ToData(parameters), reason, at);
        table.AddRange(fragments);
        table.Add(replacement);
        return Map(replacement);
    }

    public async Task<BranchHistoryView> ExecuteAsync(Guid actorId, Guid branchId, AccessCommandKey key, DateTimeOffset now,
        Func<Task> authorize, Func<Task<BranchHistoryView>> command, CancellationToken cancellationToken)
    {
        try
        {
            return await commands.ExecuteAsync(actorId, "addBranchHistory", branchId, key, now, 201, authorize, command,
                cancellationToken, resourcePath: $"{branchId:D}/history");
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.ExclusionViolation, ConstraintName: "ex_branch_history_active_period" })
        {
            throw new AccessCommandException("overlappingPeriod", "Active branch history periods overlap.");
        }
    }

    private static BranchHistoryRow Build(Guid branchId, EffectivePeriod period, BranchParametersData parameters,
        string reason, DateTimeOffset at) =>
        new()
        {
            Id = Guid.NewGuid(), BranchId = branchId, RegionId = parameters.RegionId,
            EffectiveFrom = period.From, EffectiveTo = period.To, Parameters = parameters,
            Reason = reason, Version = 1, CreatedAt = at, UpdatedAt = at
        };

    private static BranchHistoryView Map(BranchHistoryRow row)
    {
        var parameters = StorageMapper.FromData(row.Parameters);
        return new(row.Id, row.Version, row.EffectiveFrom, row.EffectiveTo, row.RegionId, parameters.Area,
            parameters.TimeZoneId, parameters.OpeningHours.ToArray(), parameters.Exceptions.ToArray(), row.Reason,
            row.CreatedAt, row.UpdatedAt, row.Archived);
    }
}
