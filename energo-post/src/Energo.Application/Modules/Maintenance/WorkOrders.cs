using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Customization;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Maintenance;

namespace Energo.Application.Modules.Maintenance;

public sealed record WorkOrderInput(Guid BranchId, Guid? EquipmentId, Guid WorkTypeId, string Title, string Description,
    DateTimeOffset ScheduledAt, DateTimeOffset DueAt, Guid? AssigneeId, Guid? ContractorId, IReadOnlyList<ChecklistItem> Checklist,
    decimal? PlannedCost, IReadOnlyDictionary<Guid, FieldValue> Fields);
public sealed record WorkFilters(DirectoryFilters Directory, WorkState? Status, Guid? AssigneeId, DateTimeOffset? From, DateTimeOffset? To);
public sealed record CalendarItemView(Guid WorkOrderId, Guid BranchId, string Title, DateTimeOffset ScheduledAt, DateTimeOffset DueAt, WorkState Status, bool Overdue);
public sealed record WorkOrderView(Guid Id, long Version, Guid BranchId, Guid? EquipmentId, Guid WorkTypeId, string Title,
    string Description, DateTimeOffset ScheduledAt, DateTimeOffset DueAt, Guid? AssigneeId, Guid? ContractorId,
    IReadOnlyList<ChecklistItem> Checklist, decimal? PlannedCost, IReadOnlyDictionary<Guid, CatalogEntryField> Fields,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived, WorkState Status, bool Overdue, decimal? ActualCost,
    Guid? PlanId, string? OccurrenceKey);
public interface IWorkOrderStore
{
    Task<WorkOrderView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken ct);
    Task<long> HighWaterAsync(CancellationToken ct);
    Task<IReadOnlyList<WorkOrderView>> ListAsync(BranchSecurity permissions, WorkFilters filters, long highWater, DirectoryPosition? after, DateTimeOffset at, CancellationToken ct);
    Task<bool> LinksAvailableAsync(Guid branchId, Guid? equipmentId, Guid workTypeId, Guid? contractorId, CancellationToken ct);
    Task<bool> ContractorAvailableAsync(Guid id, CancellationToken ct);
    Task<EntitySchema?> PublishedSchemaAsync(CancellationToken ct);
    Task<WorkOrderView> ExecuteAsync(Guid actor, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<WorkOrderView>> command, CancellationToken ct);
}

public sealed class WorkOrders(IWorkOrderStore store, IBranchStore branches, BranchDirectory branchAccess, ScopedRoleAccess access,
    ICurrentAccessReader users, IRoleAdministrationStore locations, IAggregateRepository<WorkOrder> repository,
    IAggregateRepository<Notification> notifications, IUnitOfWork unitOfWork, DirectoryCursor cursor)
{
    public Task<WorkOrderView> GetAsync(Guid id, CancellationToken ct) => branches.ReadSnapshotAsync(async () =>
        await FindAsync(id, await access.AuthorizeAsync("maintenance.read", _ => true, ct), branchAccess.ReadTime(), ct), ct);

    public Task<DirectoryPage<WorkOrderView>> ListAsync(WorkFilters filters, string? token, CancellationToken ct) => ListCoreAsync(filters, token, "workOrders", ct);

    public async Task<DirectoryPage<CalendarItemView>> CalendarAsync(DirectoryFilters filters, DateTimeOffset? from, DateTimeOffset? to, string? token, CancellationToken ct)
    {
        var page = await ListCoreAsync(new(filters, null, null, from, to), token, "calendar", ct);
        return new(page.Items.Select(x => new CalendarItemView(x.Id, x.BranchId, x.Title, x.ScheduledAt, x.DueAt, x.Status, x.Overdue)).ToArray(), page.NextCursor);
    }

    private Task<DirectoryPage<WorkOrderView>> ListCoreAsync(WorkFilters filters, string? token, string directory, CancellationToken ct) =>
        branches.ReadSnapshotAsync(async () =>
        {
            if (filters.From is { } from && filters.To is { } to && from >= to)
                throw new AccessCommandException("schemaValidationFailed", "The filter interval must be nonempty.");
            var at = branchAccess.ReadTime(); var grants = await access.AuthorizeAsync("maintenance.read", _ => true, ct);
            var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
                { directory, actor = branchAccess.ActorId(), filters, grants.Version })));
            var current = token is null ? null : cursor.Read(token, binding, at);
            var water = current?.HighWater ?? await store.HighWaterAsync(ct);
            var items = await store.ListAsync(grants, filters, water, current?.After, at, ct);
            var limit = filters.Directory.Limit;
            var next = items.Count > limit ? cursor.Write(water, new(items[limit - 1].CreatedAt, items[limit - 1].Id),
                current?.ExpiresAt ?? at.AddDays(1), binding) : null;
            return new DirectoryPage<WorkOrderView>(items.Take(limit).ToArray(), next);
        }, ct);

    public Task<WorkOrderView> CreateAsync(WorkOrderInput input, AccessCommandKey key, CancellationToken ct) =>
        ExecuteAsync("createWorkOrder", null, input.BranchId, key, async (actor, at, grants) =>
        {
            var branch = await branches.FindAsync(input.BranchId, grants, at, ct) ?? throw NotFound();
            if (branch.Archived) throw new AccessCommandException("invalidState", "The branch is archived.");
            if (!await store.LinksAvailableAsync(input.BranchId, input.EquipmentId, input.WorkTypeId, input.ContractorId, ct)) throw NotFound();
            await ValidateAssigneeAsync(input.AssigneeId, input.BranchId, at, ct);
            var schema = await store.PublishedSchemaAsync(ct);
            var fields = await branchAccess.ExtensionValuesAsync(schema, input.Fields, null, grants, ct);
            var work = new WorkOrder(Guid.NewGuid(), input.BranchId, input.WorkTypeId, input.Title, input.AssigneeId,
                input.DueAt, input.Checklist, input.ContractorId, input.PlannedCost, equipmentId: input.EquipmentId,
                description: input.Description, scheduledAt: input.ScheduledAt, schemaId: schema?.Id, fields: fields);
            repository.Add(work, new(actor, at, 1, "Work order created"));
            Notify(work, actor, at);
            return await CommitAsync(work.Id, grants, at, ct);
        }, ct);

    public Task<WorkOrderView> ActAsync(Guid id, long expected, string action, string reason, AccessCommandKey key, CancellationToken ct) =>
        ExecuteAsync(action, id, null, key, async (actor, at, grants) =>
        {
            var work = await LoadAsync(id, expected, ct); var context = new ChangeContext(actor, at, expected, reason);
            switch (action)
            {
                case "startWorkOrder": work.Start(context); break;
                case "acceptWorkOrder": work.Accept(context); break;
                case "returnWorkOrder": work.Return(context); break;
                case "cancelWorkOrder": work.Cancel(context); break;
                case "archiveWorkOrder": work.Retire(context); break;
                default: throw new AccessCommandException("schemaValidationFailed", "Unknown work action.");
            }
            return await CommitAsync(id, grants, at, ct);
        }, ct);

    public Task<WorkOrderView> SubmitAsync(Guid id, long expected, IReadOnlyDictionary<Guid, bool> answers,
        Guid[] fileIds, decimal? actualCost, string comment, IReadOnlyDictionary<Guid, string?> comments, AccessCommandKey key, CancellationToken ct) =>
        ExecuteAsync("submitWorkOrder", id, null, key, async (actor, at, grants) =>
        {
            var work = await LoadAsync(id, expected, ct);
            if (!await branches.AttachmentsAvailableAsync(fileIds, work.BranchId, ct)) throw NotFound();
            work.Submit(answers, actualCost, fileIds, new(actor, at, expected, comment), comments);
            return await CommitAsync(id, grants, at, ct);
        }, ct);

    public Task<WorkOrderView> AssignAsync(Guid id, long expected, Guid? assignee, Guid? contractor, string reason,
        AccessCommandKey key, CancellationToken ct) => ExecuteAsync("assignWorkOrder", id, null, key, async (actor, at, grants) =>
        {
            var work = await LoadAsync(id, expected, ct); var previous = work.AssigneeId;
            await ValidateAssigneeAsync(assignee, work.BranchId, at, ct);
            if (contractor is { } c && !await store.ContractorAvailableAsync(c, ct)) throw NotFound();
            work.Assign(assignee, contractor, new(actor, at, expected, reason));
            if (previous != assignee) Notify(work, actor, at);
            return await CommitAsync(id, grants, at, ct);
        }, ct);

    public Task<WorkOrderView> RescheduleAsync(Guid id, long expected, DateTimeOffset start, DateTimeOffset due, string reason,
        AccessCommandKey key, CancellationToken ct) => ExecuteAsync("rescheduleWorkOrder", id, null, key, async (actor, at, grants) =>
        {
            var work = await LoadAsync(id, expected, ct); work.Reschedule(start, due, new(actor, at, expected, reason));
            return await CommitAsync(id, grants, at, ct);
        }, ct);

    private Task<WorkOrderView> ExecuteAsync(string operation, Guid? id, Guid? branch, AccessCommandKey key,
        Func<Guid, DateTimeOffset, BranchSecurity, Task<WorkOrderView>> command, CancellationToken ct)
    {
        var actor = branchAccess.ActorId(); var at = branchAccess.ReadTime(); BranchSecurity? grants = null;
        var acceptance = operation is "acceptWorkOrder" or "returnWorkOrder";
        var execution = operation is "startWorkOrder" or "submitWorkOrder";
        return store.ExecuteAsync(actor, operation, id, key, at, async () =>
        {
            grants = await access.AuthorizeAsync(acceptance ? "maintenance.accept" : "maintenance.write",
                role => execution || role != Role.Employee, ct);
            if (id is { } target)
            {
                var work = await FindAsync(target, grants, at, ct);
                if (execution && work.AssigneeId != actor)
                {
                    var elevated = await access.AuthorizeAsync("maintenance.write", role => role != Role.Employee, ct, required: false);
                    if (await store.FindAsync(target, elevated, at, ct) is null)
                        throw new AccessCommandException("permissionDenied", "Employees may execute only their assigned work.");
                }
            }
            else if (await branches.FindAsync(branch!.Value, grants, at, ct) is null) throw NotFound();
        }, async () =>
        {
            try { return await command(actor, at, grants!); }
            catch (DomainException e)
            {
                throw new AccessCommandException(e.Code is "invalidState" or "versionConflict" or "separationOfDuties" ? e.Code : "invalidWorkOrder", e.Message);
            }
        }, ct);
    }
    private async Task ValidateAssigneeAsync(Guid? assignee, Guid branch, DateTimeOffset at, CancellationToken ct)
    {
        if (assignee is not { } id) return;
        if (await users.FindUserAsync(id, ct) is null) throw NotFound();
        var located = await locations.LocateBranchesAsync([branch], at, false, ct);
        if (located.Count != 1 || !(await users.ListAssignmentsAsync(id, ct)).Any(x => !x.Archived && x.Scope.Covers(located[0]))) throw NotFound();
    }
    private void Notify(WorkOrder work, Guid actor, DateTimeOffset at)
    {
        if (work.AssigneeId is { } assignee)
            notifications.Add(new Notification(Guid.NewGuid(), assignee, work.Id, $"Назначена работа: {work.Title}"), new(actor, at, 1, "Work assignment notification"));
    }
    private async Task<WorkOrder> LoadAsync(Guid id, long version, CancellationToken ct)
    {
        var work = await repository.FindAsync(id, ct) ?? throw NotFound();
        if (work.Version != version) throw new AccessCommandException("versionConflict", "Work order version changed.", work.Version);
        if (work.Archived) throw new AccessCommandException("invalidState", "Work order is archived.");
        return work;
    }
    private async Task<WorkOrderView> CommitAsync(Guid id, BranchSecurity grants, DateTimeOffset at, CancellationToken ct)
    { await unitOfWork.CommitAsync(ct); return await FindAsync(id, grants, at, ct); }
    private async Task<WorkOrderView> FindAsync(Guid id, BranchSecurity grants, DateTimeOffset at, CancellationToken ct) =>
        await store.FindAsync(id, grants, at, ct) ?? throw NotFound();
    private static AccessCommandException NotFound() => new("resourceNotFound", "Work order or linked resource not found.");
}
