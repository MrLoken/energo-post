using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Domain.Common;
using Energo.Domain.Modules.Registry;

namespace Energo.Application.Modules.Registry;

public sealed record AttendanceInput(Guid BranchId, Period Period, int Visitors, string Source, bool Estimated,
    AttendanceExternalId[] ExternalIds);
public sealed record AttendanceVersion(int Revision, Guid? SupersedesId, string? Reason, DateTimeOffset CreatedAt, Guid CreatedBy);
public sealed record AttendanceView(Guid Id, long Version, Guid BranchId, DateTimeOffset From, DateTimeOffset To, int Visitors,
    string Source, bool Estimated, AttendanceExternalId[] ExternalIds, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    bool Archived, AttendanceVersion RevisionInfo);

public interface IAttendanceStore
{
    Task<AttendanceView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<AttendanceView>> ListAsync(BranchSecurity permissions, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken);
    Task StageExternalIdsAsync(Guid id, AttendanceExternalId[] ids, CancellationToken cancellationToken);
    Task<AttendanceView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<AttendanceView>> command, CancellationToken cancellationToken);
}

public sealed class Occupancies(IAttendanceStore store, IBranchStore branchStore, BranchDirectory branchAccess,
    IAggregateRepository<Branch> branches, IAggregateRepository<Attendance> records, IUnitOfWork unitOfWork, DirectoryCursor cursor)
{
    public Task<DirectoryPage<AttendanceView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var now = branchAccess.ReadTime();
            var permissions = await branchAccess.AuthorizeAsync(false, cancellationToken);
            var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                directory = "occupancy", actor = branchAccess.ActorId(), filters, permissions.Version
            })));
            var current = token is null ? null : cursor.Read(token, binding, now);
            var water = current?.HighWater ?? await store.HighWaterAsync(cancellationToken);
            var items = await store.ListAsync(permissions, filters, water, current?.After, now, cancellationToken);
            var next = items.Count > filters.Limit
                ? cursor.Write(water, new(items[filters.Limit - 1].CreatedAt, items[filters.Limit - 1].Id),
                    current?.ExpiresAt ?? now.AddDays(1), binding)
                : null;
            return new DirectoryPage<AttendanceView>(items.Take(filters.Limit).ToArray(), next);
        }, cancellationToken);

    public Task<AttendanceView> GetAsync(Guid id, CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var permissions = await branchAccess.AuthorizeAsync(false, cancellationToken);
            return await FindAsync(id, permissions, branchAccess.ReadTime(), cancellationToken);
        }, cancellationToken);

    public Task<AttendanceView> CreateAsync(AttendanceInput input, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("createOccupancy", null, input.BranchId, key, async (actor, time, permissions) =>
        {
            await RequireOperatingPeriodAsync(input, true, cancellationToken);
            var id = Guid.NewGuid();
            Attendance record;
            try
            {
                record = new(id, input.BranchId, input.Period, input.Visitors, input.Source, input.Estimated,
                    actor, time, input.ExternalIds);
            }
            catch (DomainException e) { throw new AccessCommandException("invalidAttendance", e.Message); }
            records.Add(record, new(actor, time, 1, "Attendance registered"));
            await store.StageExternalIdsAsync(id, input.ExternalIds, cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);
            return await FindAsync(id, permissions, time, cancellationToken);
        }, cancellationToken);

    public Task<AttendanceView> CorrectAsync(Guid id, long version, AttendanceInput input, string reason, AccessCommandKey key,
        CancellationToken cancellationToken) =>
        ExecuteAsync("correctOccupancy", id, null, key, async (actor, time, permissions) =>
        {
            var record = await records.FindAsync(id, cancellationToken) ?? throw NotFound();
            if (record.Version != version) throw new AccessCommandException("versionConflict", "Attendance version changed.", record.Version);
            if (record.Archived) throw new AccessCommandException("invalidState", "Attendance is archived.");
            if (record.BranchId != input.BranchId)
                throw new AccessCommandException("immutableField", "An observation cannot move to another branch.");
            await RequireOperatingPeriodAsync(input, false, cancellationToken);
            try
            {
                record.Correct(input.Period, input.Visitors, input.Source, input.Estimated, input.ExternalIds,
                    new(actor, time, version, reason));
            }
            catch (DomainException e) { throw new AccessCommandException("invalidAttendance", e.Message); }
            await store.StageExternalIdsAsync(id, input.ExternalIds, cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);
            return await FindAsync(id, permissions, time, cancellationToken);
        }, cancellationToken);

    private Task<AttendanceView> ExecuteAsync(string operation, Guid? id, Guid? branchId, AccessCommandKey key,
        Func<Guid, DateTimeOffset, BranchSecurity, Task<AttendanceView>> command, CancellationToken cancellationToken)
    {
        var actor = branchAccess.ActorId();
        var time = branchAccess.ReadTime();
        BranchSecurity? permissions = null;
        return store.ExecuteAsync(actor, operation, id, key, time, async () =>
        {
            permissions = await branchAccess.AuthorizeAsync(true, cancellationToken, allowEmployeeBranch: id is null);
            if (id is { } target) await FindAsync(target, permissions, time, cancellationToken);
            else if (await branchStore.FindAsync(branchId!.Value, permissions, time, cancellationToken) is null) throw NotFound();
        }, () => command(actor, time, permissions!), cancellationToken);
    }

    private async Task RequireOperatingPeriodAsync(AttendanceInput input, bool requireActive, CancellationToken cancellationToken)
    {
        var branch = await branches.FindAsync(input.BranchId, cancellationToken) ?? throw NotFound();
        if (requireActive && branch.Archived)
            throw new AccessCommandException("invalidState", "The branch is archived.");
        var lifetime = new EffectivePeriod(branch.Parameters.Entries[0].Period.From, branch.Parameters.Entries[^1].Period.To);
        if (!lifetime.Contains(new EffectivePeriod(input.Period.From, input.Period.To)))
            throw new AccessCommandException("invalidAttendance", "Attendance must be within the branch's operation period.");
    }

    private async Task<AttendanceView> FindAsync(Guid id, BranchSecurity scopes, DateTimeOffset time, CancellationToken cancellationToken) =>
        await store.FindAsync(id, scopes, time, cancellationToken) ?? throw NotFound();

    private static AccessCommandException NotFound() => new("resourceNotFound", "Attendance or branch not found.");
}
