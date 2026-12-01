using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Modules.Calculation;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Metering;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;
using static Energo.Infrastructure.Metering.PostgresMeteringPointStore;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Calculation;

internal sealed class PostgresCalculationInputStore(EnergoDbContext db) : ICalculationInputStore
{
    public async Task<CalculationInputs> ReadAsync(Guid[] branchIds, BranchSecurity permissions, Period period, DateTimeOffset at,
        CancellationToken cancellationToken, Guid? pointId = null, string[]? zones = null)
    {
        if (db.Database.CurrentTransaction is not null)
            return await LoadAsync(branchIds, permissions, period, at, pointId, zones, cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var result = await LoadAsync(branchIds, permissions, period, at, pointId, zones, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private async Task<CalculationInputs> LoadAsync(Guid[] branchIds, BranchSecurity permissions, Period period, DateTimeOffset at,
        Guid? pointId, string[]? zones, CancellationToken cancellationToken)
    {
        var pointQuery = BranchAccess + "\nSELECT p.* FROM metering.metering_point p WHERE " + AllRecipientsVisible + """
             AND EXISTS (
                SELECT 1 FROM jsonb_array_elements_text(p."BranchIds") recipient(id)
                WHERE recipient.id::uuid = ANY(@branches)
             ) AND (@point IS NULL OR p."Id" = @point)
            """;
        var points = await db.Set<MeteringPointRow>().FromSqlRaw(pointQuery,
            [Parameter("branches", NpgsqlDbType.Array | NpgsqlDbType.Uuid, branchIds),
                Parameter("now", NpgsqlDbType.TimestampTz, at), Parameter("point", NpgsqlDbType.Uuid, pointId),
                .. ScopeParameters(permissions)])
            .AsNoTracking().ToListAsync(cancellationToken);
        var pointIds = points.Select(x => x.Id).ToArray();
        var recipientIds = points.SelectMany(x => x.BranchIds).Distinct().ToArray();
        var branches = await db.Set<BranchRow>().AsNoTracking().Where(x => recipientIds.Contains(x.Id)).ToListAsync(cancellationToken);
        var attendance = (await db.Set<AttendanceRow>().AsNoTracking().Where(x => recipientIds.Contains(x.BranchId)
            && !x.Archived && x.EffectiveFrom < period.To && period.From < x.EffectiveTo)
            .ToListAsync(cancellationToken)).Select(StorageMapper.FromRow).ToArray();
        var installations = await db.Set<InstallationRow>().AsNoTracking().Where(x => pointIds.Contains(x.PointId) && !x.Archived
            && x.EffectiveFrom < period.To && (x.EffectiveTo == null || period.From < x.EffectiveTo)).ToListAsync(cancellationToken);
        var installationIds = installations.Select(x => x.Id).ToArray();
        var readings = (await LoadReadingsAsync(installationIds, period, cancellationToken)).Select(StorageMapper.FromRow).ToArray();
        var volumes = (await db.Set<PeriodObservationRow>().AsNoTracking().Where(x => pointIds.Contains(x.OwnerId) && !x.Archived
            && x.Kind == (int)PeriodObservationKind.ResourceVolume && x.AcceptedFrom < period.To && period.From < x.AcceptedTo)
            .ToListAsync(cancellationToken)).Select(StorageMapper.FromRow).ToArray();

        var assignments = await db.Set<TariffAssignmentRow>().AsNoTracking().Where(x => pointIds.Contains(x.PointId) && !x.Archived
            && x.EffectiveFrom < period.To && (x.EffectiveTo == null || period.From < x.EffectiveTo)).ToListAsync(cancellationToken);
        var tariffIds = assignments.Select(x => x.TariffId).Distinct().ToArray();
        var tariffs = await db.Set<TariffRow>().AsNoTracking().Where(x => tariffIds.Contains(x.Id)).ToListAsync(cancellationToken);
        var allocations = (await db.Set<AllocationRuleRow>().AsNoTracking().Where(x => pointIds.Contains(x.PointId) && x.Published
            && !x.Archived && x.EffectiveFrom < period.To && (x.EffectiveTo == null || period.From < x.EffectiveTo))
            .ToListAsync(cancellationToken)).Select(StorageMapper.FromRow).ToArray();
        var spaceIds = allocations.SelectMany(x => x.Recipients).Select(x => x.SpaceId).OfType<Guid>().Distinct().ToArray();
        var spaces = await db.Set<SpaceRow>().AsNoTracking().Where(x => spaceIds.Contains(x.Id)).ToListAsync(cancellationToken);

        var resourceIds = points.Select(x => x.ResourceId).Distinct().ToArray();
        var resources = await db.Set<ResourceDefinitionRow>().AsNoTracking().Where(x => resourceIds.Contains(x.Id)).ToListAsync(cancellationToken);
        var unitIds = installations.SelectMany(x => x.Registers).Select(x => x.UnitId).OfType<Guid>()
            .Concat(points.Select(x => x.UnitId).OfType<Guid>())
            .Concat(volumes.Select(x => x.Active!.UnitId ?? x.UnitId))
            .Concat(tariffs.SelectMany(x => x.Rates).Select(x => x.UnitId)).Distinct().ToArray();
        var units = await db.Set<UnitDefinitionRow>().AsNoTracking().Where(x => unitIds.Contains(x.Id)).ToListAsync(cancellationToken);

        var version = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            BranchScope = branchIds.Distinct().Order(), period.From, period.To, pointId,
            Branches = Versions(branches), Spaces = Versions(spaces), Points = Versions(points), Installations = Versions(installations),
            Readings = readings.OrderBy(x => x.Id).Select(x => x.Active!.Id ?? x.Id),
            Volumes = volumes.OrderBy(x => x.Id).Select(x => x.Active!.Id ?? x.Id), Assignments = Versions(assignments),
            Tariffs = Versions(tariffs), Allocations = allocations.OrderBy(x => x.Id).Select(x => new { x.Id, x.Version }),
            Resources = Versions(resources), Units = Versions(units),
            Attendance = attendance.OrderBy(x => x.Id).Select(x => x.Current.Observation.Id)
        })));
        if (zones is not null)
            version = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { version, zones })));
        return new(version, branches.Select(StorageMapper.FromRow).ToArray(), spaces.Select(StorageMapper.FromRow).ToArray(),
            points.Select(StorageMapper.FromRow).ToArray(), installations.Select(StorageMapper.FromRow).ToArray(), readings,
            volumes, assignments.Select(StorageMapper.FromRow).ToArray(), tariffs.Select(StorageMapper.FromRow).ToArray(), allocations,
            resources.Select(StorageMapper.FromRow).ToArray(), units.Select(x => UnitDefinition.Restore(x.Id, x.Version, x.Archived,
                x.Code, x.Name, (Dimension)x.Dimension, x.ToBaseFactor)).ToArray())
            { Attendance = attendance };
    }

    private Task<List<ReadingRow>> LoadReadingsAsync(Guid[] installationIds, Period period, CancellationToken cancellationToken) =>
        db.Set<ReadingRow>().FromSqlInterpolated($"""
            WITH observations AS NOT MATERIALIZED (
                SELECT * FROM metering.reading
                WHERE "InstallationId" = ANY({installationIds}) AND "AcceptedAt" IS NOT NULL AND NOT "Archived"
            )
            SELECT * FROM observations WHERE "AcceptedAt" >= {period.From} AND "AcceptedAt" <= {period.To}
            UNION ALL
                (SELECT DISTINCT ON ("RegisterId") * FROM observations WHERE "AcceptedAt" < {period.From}
                    ORDER BY "RegisterId", "AcceptedAt" DESC)
            UNION ALL
                (SELECT DISTINCT ON ("RegisterId") * FROM observations WHERE "AcceptedAt" > {period.To}
                    ORDER BY "RegisterId", "AcceptedAt")
            """).AsNoTracking().ToListAsync(cancellationToken);

    private static IEnumerable<object> Versions(IEnumerable<StorageRow> rows) =>
        rows.OrderBy(x => x.Id).Select(x => new { x.Id, x.Version });
}
