using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Calculation;
using Energo.Application.Modules.Customization;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;

namespace Energo.Application.Modules.Metering;

public sealed record MeteringPointInput(string Name, Guid ResourceId, Guid UnitId, Guid[] BranchIds,
    Guid? ParentId, PointPurpose Purpose, PrimarySource PrimarySource, IReadOnlyDictionary<Guid, FieldValue> Fields);

public sealed record MeteringPointView(Guid Id, long Version, string Name, Guid ResourceId, Guid UnitId, Guid[] BranchIds,
    Guid? ParentId, PointPurpose Purpose, PrimarySource PrimarySource, IReadOnlyDictionary<Guid, CatalogEntryField> Fields,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public sealed record SourceRuleView(Guid Id, long Version, DateTimeOffset From, DateTimeOffset? To, PrimarySource Source,
    string Reason, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public interface IMeteringPointStore
{
    Task<MeteringPointView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<MeteringPointView>> ListAsync(BranchSecurity permissions, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken);
    Task<bool> FilesAvailableAsync(Guid pointId, Guid[] files, CancellationToken cancellationToken);
    Task<bool> LinksAvailableAsync(Guid resourceId, Guid unitId, CancellationToken cancellationToken);
    Task<bool> IsInUseAsync(Guid id, DateTimeOffset at, CancellationToken cancellationToken);
    Task<EntitySchema?> PublishedSchemaAsync(CancellationToken cancellationToken);
    Task<MeteringPointView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<MeteringPointView>> command, CancellationToken cancellationToken);
}

public interface ISourceRuleStore
{
    Task<long> HighWaterAsync(Guid pointId, CancellationToken cancellationToken);
    Task<IReadOnlyList<SourceRuleView>> ListAsync(Guid pointId, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, CancellationToken cancellationToken);
    void StageInitial(Guid pointId, EffectivePeriod period, PrimarySource source, DateTimeOffset at);
    Task<SourceRuleView> ReplaceAsync(Guid pointId, EffectivePeriod period, PrimarySource source, string reason,
        DateTimeOffset at, CancellationToken cancellationToken);
    Task<SourceRuleView> ExecuteAsync(Guid actorId, Guid pointId, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<SourceRuleView>> command, CancellationToken cancellationToken);
}

public sealed class MeteringPointService(IMeteringPointStore store, ISourceRuleStore sources, IBranchStore branchStore,
    BranchDirectory branchAccess, IAggregateRepository<Branch> branches, IAggregateRepository<MeteringPoint> points,
    IUnitOfWork unitOfWork, DirectoryCursor cursor, MeteringAccess access, CalculationInvalidations invalidations)
{
    public Task<DirectoryPage<MeteringPointView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var at = branchAccess.ReadTime();
            var permissions = await access.AuthorizeAsync(false, cancellationToken);
            var binding = CursorBinding("meteringPoints", null, filters, permissions);
            var current = token is null ? null : cursor.Read(token, binding, at);
            var water = current?.HighWater ?? await store.HighWaterAsync(cancellationToken);
            var items = await store.ListAsync(permissions, filters, water, current?.After, at, cancellationToken);
            var next = items.Count > filters.Limit
                ? cursor.Write(water, new(items[filters.Limit - 1].CreatedAt, items[filters.Limit - 1].Id),
                    current?.ExpiresAt ?? at.AddDays(1), binding)
                : null;
            return new DirectoryPage<MeteringPointView>(items.Take(filters.Limit).ToArray(), next);
        }, cancellationToken);

    public Task<MeteringPointView> GetAsync(Guid id, CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var permissions = await access.AuthorizeAsync(false, cancellationToken);
            return await FindAsync(id, permissions, branchAccess.ReadTime(), cancellationToken);
        }, cancellationToken);

    public Task<MeteringPointView> CreateAsync(MeteringPointInput input, AccessCommandKey key, CancellationToken cancellationToken)
    {
        var actorId = branchAccess.ActorId();
        var at = branchAccess.ReadTime();
        BranchSecurity? permissions = null;
        return store.ExecuteAsync(actorId, "createMeteringPoint", null, key, at, async () =>
        {
            permissions = await access.AuthorizeAsync(true, cancellationToken);
            foreach (var branchId in input.BranchIds)
                if (await branchStore.FindAsync(branchId, permissions, at, cancellationToken) is null)
                    throw NotFound();
            if (input.ParentId is { } parent) await FindAsync(parent, permissions, at, cancellationToken);
        }, async () =>
        {
            if (input.BranchIds.Length == 0)
                throw new AccessCommandException("invalidMeteringData", "A point must serve at least one branch.");
            if (!await store.LinksAvailableAsync(input.ResourceId, input.UnitId, cancellationToken))
                throw new AccessCommandException("invalidMeteringData", "The resource and unit must be active and compatible.");
            var starts = new List<DateTimeOffset>(input.BranchIds.Length);
            foreach (var branchId in input.BranchIds)
            {
                var branch = await branches.FindAsync(branchId, cancellationToken) ?? throw NotFound();
                if (branch.Archived || branch.Parameters.Entries[^1].Period.To <= at)
                    throw new AccessCommandException("invalidState", "A recipient branch no longer operates.");
                starts.Add(branch.Parameters.Entries[0].Period.From);
            }
            var fields = await branchAccess.ExtensionValuesAsync(await store.PublishedSchemaAsync(cancellationToken),
                input.Fields, null, permissions!, cancellationToken);
            var period = new EffectivePeriod(starts.Max(), null);
            MeteringPoint point;
            try
            {
                point = new(Guid.NewGuid(), input.ResourceId, input.ParentId, input.Purpose, input.BranchIds, period,
                    input.PrimarySource, input.Name, input.UnitId, fields);
                if (input.ParentId is { } parentId)
                {
                    var parent = await points.FindAsync(parentId, cancellationToken) ?? throw NotFound();
                    if (parent.Archived) throw new AccessCommandException("invalidState", "The parent point is archived.");
                    MeteringTopology.ValidateParent(point, parent, disjointCoverage: false);
                }
            }
            catch (DomainException e) { throw new AccessCommandException("invalidMeteringData", e.Message); }

            points.Add(point, new(actorId, at, 1, "Metering point created"));
            sources.StageInitial(point.Id, period, input.PrimarySource, at);
            await unitOfWork.CommitAsync(cancellationToken);
            return await FindAsync(point.Id, permissions!, at, cancellationToken);
        }, cancellationToken);
    }

    public Task<MeteringPointView> ArchiveAsync(Guid id, long version, string reason, AccessCommandKey key, CancellationToken cancellationToken)
    {
        var actorId = branchAccess.ActorId();
        var at = branchAccess.ReadTime();
        BranchSecurity? permissions = null;
        return store.ExecuteAsync(actorId, "archiveMeteringPoint", id, key, at, async () =>
        {
            permissions = await access.AuthorizeAsync(true, cancellationToken);
            await FindAsync(id, permissions, at, cancellationToken);
        }, async () =>
        {
            var point = await LoadAsync(id, version, cancellationToken);
            if (await store.IsInUseAsync(id, at, cancellationToken))
                throw new AccessCommandException("invalidState", "An active child, installation, allocation or tariff still uses the point.");
            point.Retire(new(actorId, at, version, reason));
            await unitOfWork.CommitAsync(cancellationToken);
            return await FindAsync(id, permissions!, at, cancellationToken);
        }, cancellationToken);
    }

    public Task<DirectoryPage<SourceRuleView>> ListSourcesAsync(Guid id, DirectoryFilters filters, string? token,
        CancellationToken cancellationToken) => branchStore.ReadSnapshotAsync(async () =>
    {
        var at = branchAccess.ReadTime();
        var permissions = await access.AuthorizeAsync(false, cancellationToken);
        var point = await FindAsync(id, permissions, at, cancellationToken);
        var binding = CursorBinding("sourceRules", id, filters, permissions);
        var current = token is null ? null : cursor.Read(token, binding, at);
        if (filters.BranchId is not null || filters.RegionId is not null)
        {
            var matched = false;
            foreach (var branchId in point.BranchIds.Where(x => filters.BranchId is null || filters.BranchId == x))
            {
                var branch = await branchStore.FindAsync(branchId, permissions, at, cancellationToken);
                if (branch is not null && (filters.RegionId is null || branch.RegionId == filters.RegionId))
                {
                    matched = true;
                    break;
                }
            }
            if (!matched) return new DirectoryPage<SourceRuleView>([], null);
        }
        var water = current?.HighWater ?? await sources.HighWaterAsync(id, cancellationToken);
        var items = await sources.ListAsync(id, filters, water, current?.After, cancellationToken);
        var next = items.Count > filters.Limit
            ? cursor.Write(water, new(items[filters.Limit - 1].CreatedAt, items[filters.Limit - 1].Id),
                current?.ExpiresAt ?? at.AddDays(1), binding)
            : null;
        return new DirectoryPage<SourceRuleView>(items.Take(filters.Limit).ToArray(), next);
    }, cancellationToken);

    public Task<SourceRuleView> CreateSourceAsync(Guid id, long version, EffectivePeriod period, PrimarySource source, string reason,
        AccessCommandKey key, CancellationToken cancellationToken)
    {
        var actorId = branchAccess.ActorId();
        var at = branchAccess.ReadTime();
        return sources.ExecuteAsync(actorId, id, key, at, async () =>
        {
            var permissions = await access.AuthorizeAsync(true, cancellationToken);
            await FindAsync(id, permissions, at, cancellationToken);
        }, async () =>
        {
            var point = await LoadAsync(id, version, cancellationToken);
            var affectsConsumption = point.Source.Entries.Any(x => x.Value != source && x.Period.Overlaps(period));
            try { point.ChangeSource(period, source, new(actorId, at, version, reason)); }
            catch (DomainException e) { throw new AccessCommandException("invalidMeteringData", e.Message); }

            var result = await sources.ReplaceAsync(id, period, source, reason, at, cancellationToken);
            if (affectsConsumption) invalidations.StageSource(point.Id, period, at);
            await unitOfWork.CommitAsync(cancellationToken);
            return result;
        }, cancellationToken);
    }

    private string CursorBinding(string directory, Guid? parent, DirectoryFilters filters, BranchSecurity permissions) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            directory, parent, actor = branchAccess.ActorId(), filters, permissions.Version
        })));

    private async Task<MeteringPoint> LoadAsync(Guid id, long version, CancellationToken cancellationToken)
    {
        var point = await points.FindAsync(id, cancellationToken) ?? throw NotFound();
        if (point.Version != version) throw new AccessCommandException("versionConflict", "Metering point version changed.", point.Version);
        if (point.Archived) throw new AccessCommandException("invalidState", "The metering point is archived.");
        return point;
    }

    private async Task<MeteringPointView> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken) =>
        await store.FindAsync(id, permissions, at, cancellationToken) ?? throw NotFound();

    private static AccessCommandException NotFound() => new("resourceNotFound", "Metering point or recipient branch was not found.");
}
