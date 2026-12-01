using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Metering;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;

namespace Energo.Application.Modules.Calculation;

public sealed record AllocationRecipientInput(Guid BranchId, Guid? SpaceId, decimal? Share);
public sealed record AllocationInput(Guid PointId, EffectivePeriod Period, AllocationMethod Method, AllocationRecipientInput[] Recipients, string Reason);
public sealed record AllocationView(Guid Id, long Version, Guid PointId, DateTimeOffset From, DateTimeOffset? To, AllocationMethod Method,
    AllocationRecipientInput[] Recipients, string Reason, bool Published, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);
public sealed record AllocationAreaDependency(Guid PointId, DateTimeOffset From, DateTimeOffset? To);

public interface IAllocationStore
{
    Task<AllocationView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<AllocationView>> ListAsync(DirectoryFilters filters, BranchSecurity permissions, long water,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken);
    Task<AllocationAreaDependency[]> AffectedByAreaAsync(Guid branchId, Guid? spaceId, EffectivePeriod period,
        CancellationToken cancellationToken);
    Task<AllocationView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<AllocationView>> command, CancellationToken cancellationToken);
}

public sealed class AllocationService(IAllocationStore store, IMeteringPointStore points, IBranchStore branchStore,
    BranchDirectory branchAccess, ScopedRoleAccess access, IAggregateRepository<AllocationRule> allocations,
    IAggregateRepository<MeteringPoint> pointRecords, IAggregateRepository<Branch> branches, IAggregateRepository<Space> spaces,
    IUnitOfWork unitOfWork, DirectoryCursor cursor, CalculationInvalidations invalidations)
{
    public Task<DirectoryPage<AllocationView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var now = branchAccess.ReadTime();
            var grants = await AuthorizeAsync(false, cancellationToken);
            var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                directory = "allocationRules", actor = branchAccess.ActorId(), filters, grants.Version
            })));
            var current = token is null ? null : cursor.Read(token, binding, now);
            var water = current?.HighWater ?? await store.HighWaterAsync(cancellationToken);
            var items = await store.ListAsync(filters, grants, water, current?.After, now, cancellationToken);
            var limit = filters.Limit;
            var next = items.Count > limit ? cursor.Write(water, new(items[limit - 1].CreatedAt, items[limit - 1].Id),
                current?.ExpiresAt ?? now.AddDays(1), binding) : null;
            return new DirectoryPage<AllocationView>(items.Take(limit).ToArray(), next);
        }, cancellationToken);

    public Task<AllocationView> GetAsync(Guid id, CancellationToken cancellationToken) => branchStore.ReadSnapshotAsync(async () =>
        await FindAsync(id, await AuthorizeAsync(false, cancellationToken), branchAccess.ReadTime(), cancellationToken),
        cancellationToken);

    public Task<AllocationView> CreateAsync(AllocationInput input, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("createAllocationRule", null, input.PointId, key, async (actor, at, _) =>
        {
            var rule = Build(input);
            await ValidateAsync(rule, publishing: false, cancellationToken);
            allocations.Add(rule, new(actor, at, 1, input.Reason));
            return rule.Id;
        }, cancellationToken);

    public Task<AllocationView> CorrectAsync(Guid id, long version, AllocationInput input, string reason,
        AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("correctAllocationRule", id, input.PointId, key, async (actor, at, _) =>
        {
            var old = await LoadAsync(id, version, cancellationToken);
            if (!old.Published)
                throw new AccessCommandException("invalidState", "Correction requires a published allocation.");
            if (input.PointId != old.PointId)
                throw new AccessCommandException("immutableField", "An allocation correction must keep the metering point.");
            if (!old.Period.Contains(input.Period))
                throw new AccessCommandException("invalidMeteringData", "The correction must be inside the published interval.");
            var draft = Build(input, old.Id);
            await ValidateAsync(draft, publishing: false, cancellationToken);
            allocations.Add(draft, new(actor, at, 1, reason));
            return draft.Id;
        }, cancellationToken);

    public Task<AllocationView> PublishAsync(Guid id, long version, string reason, AccessCommandKey key,
        CancellationToken cancellationToken) =>
        ExecuteAsync("publishAllocationRule", id, null, key, async (actor, at, grants) =>
        {
            var rule = await LoadAsync(id, version, cancellationToken);
            var areas = await ValidateAsync(rule, publishing: true, cancellationToken);
            rule.Publish(new(actor, at, version, reason), areas);
            if (rule.SupersedesId is { } supersedes)
            {
                await FindAsync(supersedes, grants, at, cancellationToken);
                var old = await allocations.FindAsync(supersedes, cancellationToken) ?? throw NotFound();
                if (old.Archived) throw new AccessCommandException("invalidState", "The source allocation is already retired.");
                foreach (var fragment in old.ReplacePublishedInterval(rule.Period, new(actor, at, old.Version, reason)))
                    allocations.Add(fragment, new(actor, at, 1, reason));
            }
            invalidations.StageAllocation(rule.PointId, rule.Period, at);
            return id;
        }, cancellationToken);

    public Task<AllocationView> ArchiveAsync(Guid id, long version, string reason, AccessCommandKey key,
        CancellationToken cancellationToken) =>
        ExecuteAsync("archiveAllocationRule", id, null, key, async (actor, at, _) =>
        {
            var rule = await LoadAsync(id, version, cancellationToken);
            rule.Retire(new(actor, at, version, reason));
            if (rule.Published) invalidations.StageAllocation(rule.PointId, rule.Period, at);
            return id;
        }, cancellationToken);

    private Task<AllocationView> ExecuteAsync(string operation, Guid? id, Guid? pointId, AccessCommandKey key,
        Func<Guid, DateTimeOffset, BranchSecurity, Task<Guid>> command, CancellationToken cancellationToken)
    {
        var actor = branchAccess.ActorId();
        var at = branchAccess.ReadTime();
        BranchSecurity? grants = null;
        return store.ExecuteAsync(actor, operation, id, key, at, async () =>
        {
            grants = await AuthorizeAsync(true, cancellationToken);
            if (id is { } target) await FindAsync(target, grants, at, cancellationToken);
            if (pointId is { } point && await points.FindAsync(point, grants, at, cancellationToken) is null)
                throw NotFound();
        }, async () =>
        {
            try
            {
                var result = await command(actor, at, grants!);
                await unitOfWork.CommitAsync(cancellationToken);
                return await FindAsync(result, grants!, at, cancellationToken);
            }
            catch (DomainException e) when (e.Code is "overlappingPeriod" or "alreadyPublished")
            {
                throw new AccessCommandException(e.Code, e.Message);
            }
            catch (DomainException e)
            {
                throw new AccessCommandException("invalidMeteringData", e.Message);
            }
        }, cancellationToken);
    }

    private async Task<IReadOnlyDictionary<Guid, decimal>?> ValidateAsync(AllocationRule rule, bool publishing,
        CancellationToken cancellationToken)
    {
        var point = await pointRecords.FindAsync(rule.PointId, cancellationToken) ?? throw NotFound();
        if (point.Archived) throw new AccessCommandException("invalidState", "The metering point is archived.");
        var pointLifetime = new EffectivePeriod(point.Source.Entries[0].Period.From, point.Source.Entries[^1].Period.To);
        Rules.Require(pointLifetime.Contains(rule.Period), "invalidAllocationPeriod", "The allocation is outside the point lifetime.");
        var areas = new Dictionary<Guid, decimal>();
        foreach (var recipient in rule.Recipients)
        {
            Rules.Require(point.BranchIds.Contains(recipient.BranchId), "invalidRecipients",
                "An allocation recipient must be served by the metering point.");
            var branch = await branches.FindAsync(recipient.BranchId, cancellationToken) ?? throw NotFound();
            if (branch.Archived) throw new AccessCommandException("invalidState", "An allocation recipient is archived.");
            RequireLifetime(branch.Parameters.Entries[0].Period.From, branch.Parameters.Entries[^1].Period.To);
            if (recipient.SpaceId is { } spaceId)
            {
                var space = await spaces.FindAsync(spaceId, cancellationToken);
                if (space is null || space.BranchId != branch.Id) throw NotFound();
                if (space.Archived) throw new AccessCommandException("invalidState", "An allocation recipient is archived.");
                RequireLifetime(space.Area.Entries[0].Period.From, space.Area.Entries[^1].Period.To);
                if (publishing && rule.Method == AllocationMethod.HistoricalArea)
                    areas.Add(recipient.Id, space.Area.At(rule.Period.From));
            }
            else if (publishing && rule.Method == AllocationMethod.HistoricalArea)
                areas.Add(recipient.Id, branch.Parameters.At(rule.Period.From).Area);
        }
        return publishing && rule.Method == AllocationMethod.HistoricalArea ? areas : null;

        void RequireLifetime(DateTimeOffset from, DateTimeOffset? to) =>
            Rules.Require(new EffectivePeriod(from, to).Contains(rule.Period), "invalidAllocationPeriod",
                "The allocation period is outside the recipient operating lifetime.");
    }

    private static AllocationRule Build(AllocationInput input, Guid? previous = null)
    {
        var useShares = input.Method == AllocationMethod.FixedShares;
        Rules.Require(input.Recipients.All(x => useShares == x.Share.HasValue), "invalidAllocationShare",
            "Fixed-share allocations require a share per recipient and area allocations derive shares from history.");
        var recipients = input.Recipients.Select(x => new AllocationRecipient(x.SpaceId ?? x.BranchId, x.BranchId, x.SpaceId, x.Share ?? 0));
        return new AllocationRule(Guid.NewGuid(), input.PointId, input.Period, input.Method, recipients, input.Reason, previous);
    }

    private async Task<AllocationRule> LoadAsync(Guid id, long expected, CancellationToken cancellationToken)
    {
        var rule = await allocations.FindAsync(id, cancellationToken) ?? throw NotFound();
        if (rule.Version != expected) throw new AccessCommandException("versionConflict", "Allocation version changed.", rule.Version);
        if (rule.Archived) throw new AccessCommandException("invalidState", "The allocation is archived.");
        return rule;
    }

    private Task<BranchSecurity> AuthorizeAsync(bool write, CancellationToken cancellationToken) =>
        access.AuthorizeAsync(write ? "calculation.write" : "calculation.read",
            role => !write || role is Role.Operations or Role.RegionalManager or Role.Administrator, cancellationToken);

    private async Task<AllocationView> FindAsync(Guid id, BranchSecurity grants, DateTimeOffset at, CancellationToken cancellationToken) =>
        await store.FindAsync(id, grants, at, cancellationToken) ?? throw NotFound();

    private static AccessCommandException NotFound() => new("resourceNotFound", "Allocation, point or recipient was not found.");
}
