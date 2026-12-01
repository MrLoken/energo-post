using Energo.Application.Modules.Access;
using Energo.Application.Modules.Metering;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Exchange;
using Energo.Domain.Modules.Metering;
using Energo.Infrastructure.Identity;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;
using static Energo.Infrastructure.Metering.PostgresMeteringPointStore;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Metering;

internal sealed class PostgresVerificationStore(EnergoDbContext db, AccessCommandTransaction commands) : IVerificationStore
{
    public Task<long> HighWaterAsync(Guid meterId, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<long>($"""
            SELECT coalesce(max("DirectorySequence"), 0) AS "Value"
            FROM metering.meter_verification WHERE "MeterId" = {meterId}
            """).SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<VerificationView>> ListAsync(Guid meterId, BranchSecurity permissions, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var sql = BranchAccess + "\n" + """
            SELECT v.* FROM metering.meter_verification v
            WHERE v."MeterId" = @parent AND v."DirectorySequence" <= @high_water
              AND (@archived OR NOT v."Archived")
              AND (@network OR EXISTS (
                  SELECT 1 FROM exchange.stored_file f JOIN branch_access a ON a."Id" = f."BranchId"
                  WHERE f."Id" = v."CertificateFileId" AND NOT f."Archived" AND f."State" = @ready
              ))
              AND (@search IS NULL OR strpos(lower(v."Reason"), lower(@search)) > 0
                  OR strpos(CASE v."Result" WHEN 0 THEN 'passed' ELSE 'failed' END, lower(@search)) > 0)
            """ + Paging("v.\"CreatedAt\"", "v.\"Id\"", filters.Sort);
        object[] parameters = [.. Parameters(filters, highWater, after, at), Parameter("parent", NpgsqlDbType.Uuid, meterId),
            Parameter("ready", NpgsqlDbType.Integer, (int)FileState.Ready), .. ScopeParameters(permissions)];
        var rows = await db.Set<MeterVerificationRow>().FromSqlRaw(sql, parameters).AsNoTracking().ToListAsync(cancellationToken);
        return rows.Select(Map).ToArray();
    }

    public VerificationView Stage(Guid meterId, VerificationInput input, DateTimeOffset at)
    {
        var row = new MeterVerificationRow
        {
            Id = Guid.NewGuid(), MeterId = meterId, VerifiedOn = input.VerifiedOn, ValidUntil = input.ValidUntil,
            Result = (int)input.Result, CertificateFileId = input.CertificateFileId, Reason = input.Reason,
            Version = 1, CreatedAt = at, UpdatedAt = at
        };
        db.Set<MeterVerificationRow>().Add(row);
        return Map(row);
    }

    public Task<VerificationView> ExecuteAsync(Guid actorId, Guid meterId, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<VerificationView>> command, CancellationToken cancellationToken) =>
        commands.ExecuteAsync(actorId, "createVerification", meterId, key, at, 201, authorize, command,
            cancellationToken, resourcePath: $"{meterId:D}/verifications");

    private static VerificationView Map(MeterVerificationRow row) =>
        new(row.Id, row.Version, row.VerifiedOn, row.ValidUntil, Rules.EnumValue((VerificationResult)row.Result),
            row.CertificateFileId, row.Reason, row.CreatedAt, row.UpdatedAt, row.Archived);
}
