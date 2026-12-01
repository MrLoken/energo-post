using Energo.Application.Modules.Access;
using Energo.Application.Modules.Customization;
using Energo.Application.Modules.Maintenance;
using Energo.Application.Modules.Registry;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Maintenance;
using Energo.Infrastructure.Identity;
using Energo.Infrastructure.Mapping;
using Energo.Persistence;
using Energo.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using static Energo.Infrastructure.Identity.PostgresAccessDirectoryReader;
using static Energo.Infrastructure.Registry.PostgresBranchStore;

namespace Energo.Infrastructure.Maintenance;

internal sealed class PostgresWorkOrderStore(EnergoDbContext db, AccessCommandTransaction commands) : IWorkOrderStore
{
    private static readonly Guid ExtensionTypeId = Guid.Parse("a25e8d7e-cd45-58fb-9a86-cc417f35f970");
    private static readonly string Projection = "SELECT s.* " + From + """ JOIN maintenance.work_order s ON s."BranchId" = b."Id" """;
    public async Task<WorkOrderView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken ct)
    {
        object[] args = [Parameter("id", NpgsqlDbType.Uuid, id), Parameter("now", NpgsqlDbType.TimestampTz, at), .. ScopeParameters(permissions)];
        var sql = Projection + """ WHERE s."Id" = @id AND """ + Visible;
        var rows = await db.Set<WorkOrderRow>().FromSqlRaw(sql, args).AsNoTracking().ToListAsync(ct);
        return (await MapAsync(rows, at, ct)).SingleOrDefault();
    }
    public Task<long> HighWaterAsync(CancellationToken ct) => db.Database.SqlQuery<long>(
        $"SELECT coalesce(max(\"DirectorySequence\"), 0) AS \"Value\" FROM maintenance.work_order").SingleAsync(ct);
    public async Task<IReadOnlyList<WorkOrderView>> ListAsync(BranchSecurity permissions, WorkFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken ct)
    {
        var sql = Projection + """
             JOIN LATERAL (SELECT min(e."OccurredAt") AS created FROM exchange.audit_entry e
                WHERE e."EntityType" = 'WorkOrder' AND e."EntityId" = s."Id") audit ON true
             WHERE
            """ + Visible + """

              AND s."DirectorySequence" <= @high_water AND (@archived OR NOT s."Archived")
              AND (@branch IS NULL OR s."BranchId" = @branch) AND (@region IS NULL OR location.region = @region)
              AND (@search IS NULL OR strpos(lower(s."Title"), lower(@search)) > 0 OR strpos(lower(s."Description"), lower(@search)) > 0)
              AND (@state IS NULL OR s."State" = @state) AND (@assignee IS NULL OR s."AssigneeId" = @assignee)
              AND (@from IS NULL OR s."DueAt" >= @from) AND (@to IS NULL OR s."ScheduledAt" < @to)
            """ + Paging("""coalesce(audit.created, s."RecordedAt")""", "s.\"Id\"", filters.Directory.Sort);
        object[] args = [.. Parameters(filters.Directory, highWater, after, at), .. ScopeParameters(permissions),
            Parameter("state", NpgsqlDbType.Integer, filters.Status is { } state ? (int)state : null),
            Parameter("assignee", NpgsqlDbType.Uuid, filters.AssigneeId),
            Parameter("from", NpgsqlDbType.TimestampTz, filters.From?.ToUniversalTime()), Parameter("to", NpgsqlDbType.TimestampTz, filters.To?.ToUniversalTime())];
        return await MapAsync(await db.Set<WorkOrderRow>().FromSqlRaw(sql, args).AsNoTracking().ToListAsync(ct), at, ct);
    }
    public async Task<bool> LinksAvailableAsync(Guid branchId, Guid? equipmentId, Guid workTypeId, Guid? contractorId, CancellationToken ct)
    {
        if (equipmentId is { } equipment && !await db.Set<EquipmentRow>().AnyAsync(x => x.Id == equipment && x.BranchId == branchId && !x.Archived, ct)) return false;
        if (contractorId is { } contractor && !await ContractorAvailableAsync(contractor, ct)) return false;
        return await (from item in db.Set<CatalogItemRow>() join catalog in db.Set<CatalogDefinitionRow>() on item.CatalogId equals catalog.Id
            where item.Id == workTypeId && !item.Archived && !catalog.Archived && catalog.Kind == (int)CatalogKind.WorkTypes select item.Id).AnyAsync(ct);
    }
    public Task<bool> ContractorAvailableAsync(Guid id, CancellationToken ct) => db.Set<ContractorRow>().AnyAsync(x => x.Id == id && !x.Archived, ct);
    public async Task<EntitySchema?> PublishedSchemaAsync(CancellationToken ct)
    {
        var row = await db.Set<EntitySchemaRow>().AsNoTracking().Where(x => x.TypeId == ExtensionTypeId && !x.Archived && x.State == (int)DefinitionState.Published)
            .OrderByDescending(x => x.SchemaVersion).FirstOrDefaultAsync(ct);
        return row is null ? null : StorageMapper.FromRow(row);
    }
    public Task<WorkOrderView> ExecuteAsync(Guid actor, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<WorkOrderView>> command, CancellationToken ct) =>
        commands.ExecuteAsync(actor, operation, id, key, at, operation == "createWorkOrder" ? 201 : 200, authorize, command, ct);
    private async Task<WorkOrderView[]> MapAsync(IReadOnlyList<WorkOrderRow> rows, DateTimeOffset at, CancellationToken ct)
    {
        if (rows.Count == 0) return [];
        var ids = rows.Select(x => x.Id).ToArray();
        var times = await db.Set<AuditEntryRow>().Where(x => x.EntityType == nameof(WorkOrder) && ids.Contains(x.EntityId))
            .GroupBy(x => x.EntityId).Select(g => new { Id = g.Key, Created = g.Min(x => x.OccurredAt), Updated = g.Max(x => x.OccurredAt) }).ToDictionaryAsync(x => x.Id, ct);
        return rows.Select(row =>
        {
            var work = StorageMapper.FromRow(row); var time = times.GetValueOrDefault(row.Id);
            return new WorkOrderView(work.Id, work.Version, work.BranchId, work.EquipmentId, work.WorkTypeId, work.Title,
                work.Description, work.ScheduledAt, work.DueAt, work.AssigneeId, work.ContractorId, work.Checklist, work.PlannedCost,
                work.Fields.ToDictionary(x => x.Key, x => CatalogEntryField.FromValue(x.Value)), time?.Created ?? row.RecordedAt,
                time?.Updated ?? row.RecordedAt, work.Archived, work.State, work.IsOverdue(at), work.ActualCost, work.PlanId, work.OccurrenceKey);
        }).ToArray();
    }
}
