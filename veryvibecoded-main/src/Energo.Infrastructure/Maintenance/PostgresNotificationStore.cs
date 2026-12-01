using Energo.Application.Modules.Access;
using Energo.Application.Modules.Maintenance;
using Energo.Application.Modules.Registry;
using Energo.Infrastructure.Identity;
using Energo.Persistence;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Maintenance;

internal sealed class PostgresNotificationStore(EnergoDbContext db, AccessCommandTransaction commands) : INotificationStore
{
    // A target is authorized through its owning module, never merely through the notification recipient.
    private static readonly string Projection = """
        SELECT n."Id", n."Version", 'Уведомление о работе' AS "Title",
          CASE WHEN length(n."Message") > 500 THEN left(n."Message",499) || '…' ELSE n."Message" END AS "Body",
          'workOrder' AS "TargetType", n."RelatedEntityId" AS "TargetId",
          coalesce(audit.created,n."RecordedAt") AS "CreatedAt", n."ReadAt"
        """ + From + """
         JOIN maintenance.work_order w ON w."BranchId" = b."Id"
         JOIN maintenance.notification n ON n."RelatedEntityId" = w."Id"
         JOIN LATERAL (SELECT min(e."OccurredAt") AS created FROM exchange.audit_entry e
           WHERE e."EntityType" = 'Notification' AND e."EntityId" = n."Id") audit ON true
         WHERE n."RecipientId" = @recipient AND
        """ + Visible;
    public Task<long> HighWaterAsync(CancellationToken ct) => db.Database.SqlQuery<long>(
        $"SELECT coalesce(max(\"DirectorySequence\"),0) AS \"Value\" FROM maintenance.notification").SingleAsync(ct);
    public async Task<NotificationView?> FindAsync(Guid id, Guid recipient, BranchSecurity grants, DateTimeOffset at, CancellationToken ct)
    {
        var sql = Projection + """ AND n."Id" = @id """;
        object[] args = [Parameter("id", NpgsqlDbType.Uuid, id), Parameter("recipient", NpgsqlDbType.Uuid, recipient), Parameter("now", NpgsqlDbType.TimestampTz, at), .. ScopeParameters(grants)];
        return (await db.Database.SqlQueryRaw<NotificationView>(sql, args).ToListAsync(ct)).SingleOrDefault();
    }
    public async Task<IReadOnlyList<NotificationView>> ListAsync(Guid recipient, BranchSecurity grants, DirectoryFilters filters, long water, DirectoryPosition? after, DateTimeOffset at, CancellationToken ct)
    {
        var sql = Projection + """

          AND n."DirectorySequence" <= @high_water AND (@archived OR NOT n."Archived")
          AND (@branch IS NULL OR b."Id" = @branch) AND (@region IS NULL OR location.region = @region)
          AND (@search IS NULL OR strpos(lower(n."Message"),lower(@search)) > 0)
        """ + Paging("""coalesce(audit.created,n."RecordedAt")""", "n.\"Id\"", filters.Sort);
        object[] args = [Parameter("recipient", NpgsqlDbType.Uuid, recipient), .. Parameters(filters, water, after, at), .. ScopeParameters(grants)];
        return await db.Database.SqlQueryRaw<NotificationView>(sql, args).ToListAsync(ct);
    }
    public Task<NotificationView> ExecuteAsync(Guid actor, Guid id, AccessCommandKey key, DateTimeOffset at, Func<Task> authorize, Func<Task<NotificationView>> command, CancellationToken ct) =>
        commands.ExecuteAsync(actor, "markNotificationRead", id, key, at, 200, authorize, command, ct);
}
