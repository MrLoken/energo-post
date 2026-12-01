using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Calculation;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;

namespace Energo.Application.Modules.Metering;

public sealed record PeriodVolumeInput(Guid PointId, Guid UnitId, string Zone, Period Period, decimal Volume,
    ObservationSource Source, bool Estimated, Guid[] FileIds, VolumeExternalId[] ExternalIds);
public sealed record PeriodVolumeView(Guid Id, Guid ObservationId, long Version, Guid PointId, Guid UnitId, string Zone,
    DateTimeOffset From, DateTimeOffset To, decimal Volume, ObservationSource Source, bool Estimated, Guid[] FileIds,
    VolumeExternalId[] ExternalIds, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived, ObservationState State,
    int Number, Guid? SupersedesId, string? Reason, Guid AuthorId);

public interface IPeriodVolumeStore
{
    Task<PeriodVolumeView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<PeriodVolumeView>> ListAsync(DirectoryFilters filters, BranchSecurity permissions, long water,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken);
    Task ReserveExternalIdsAsync(Guid observationId, VolumeExternalId[] ids, CancellationToken cancellationToken);
    Task<PeriodVolumeView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<PeriodVolumeView>> command, CancellationToken cancellationToken);
}

public sealed class PeriodVolumeService(IPeriodVolumeStore store, IMeteringPointStore points, IBranchStore branchStore,
    BranchDirectory branchAccess, MeteringAccess access, IAggregateRepository<Branch> branches,
    IAggregateRepository<PeriodObservation> observations, CalculationInvalidations invalidations, IUnitOfWork unitOfWork, DirectoryCursor cursor)
{
    public Task<DirectoryPage<PeriodVolumeView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var now = branchAccess.ReadTime();
            var grants = await access.AuthorizeAsync(false, cancellationToken);
            var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                directory = "periodVolumes", actor = branchAccess.ActorId(), filters, grants.Version
            })));
            var current = token is null ? null : cursor.Read(token, binding, now);
            var water = current?.HighWater ?? await store.HighWaterAsync(cancellationToken);
            var items = await store.ListAsync(filters, grants, water, current?.After, now, cancellationToken);
            var limit = filters.Limit;
            var next = items.Count > limit ? cursor.Write(water, new(items[limit - 1].CreatedAt, items[limit - 1].Id),
                current?.ExpiresAt ?? now.AddDays(1), binding) : null;
            return new DirectoryPage<PeriodVolumeView>(items.Take(limit).ToArray(), next);
        }, cancellationToken);

    public Task<PeriodVolumeView> GetAsync(Guid id, CancellationToken cancellationToken) => branchStore.ReadSnapshotAsync(async () =>
        await FindAsync(id, await access.AuthorizeAsync(false, cancellationToken), branchAccess.ReadTime(), cancellationToken),
        cancellationToken);

    public Task<PeriodVolumeView> CreateAsync(PeriodVolumeInput input, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("createPeriodVolume", null, input.PointId, key, async (actor, at, point, _) =>
        {
            if (point.Archived)
                throw new AccessCommandException("invalidState", "The metering point is archived.");
            await ValidateAsync(point, input.Period, input.UnitId, input.FileIds, cancellationToken);
            var volume = new PeriodObservation(Guid.NewGuid(), point.Id, input.UnitId, PeriodObservationKind.ResourceVolume,
                input.Period, input.Volume, input.Source, false, input.Estimated, actor, at, input.Zone, input.FileIds, input.ExternalIds);
            observations.Add(volume, new(actor, at, 1, "Initial observation"));
            invalidations.StageVolume(volume, null, at);
            await store.ReserveExternalIdsAsync(volume.Id, input.ExternalIds, cancellationToken);
            return volume.Id;
        }, cancellationToken);

    public Task<PeriodVolumeView> CorrectAsync(Guid id, long version, PeriodVolumeInput input, string reason,
        AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("correctPeriodVolume", id, null, key, async (actor, at, point, target) =>
        {
            var view = target!;
            var volume = await LoadAsync(view, version, cancellationToken);
            var previous = volume.Active;
            if (input.PointId != point.Id)
                throw new AccessCommandException("immutableField", "A direct volume cannot move to another metering point.");
            await ValidateAsync(point, input.Period, input.UnitId, input.FileIds, cancellationToken);
            volume.Correct(input.Period, input.Volume, input.Source, false, input.Estimated, new(actor, at, version, reason),
                input.UnitId, input.Zone, input.FileIds, view.Number, input.ExternalIds);
            invalidations.StageVolume(volume, previous, at);
            await store.ReserveExternalIdsAsync(volume.Id, input.ExternalIds, cancellationToken);
            return volume.Revisions[^1].Id!.Value;
        }, cancellationToken);

    public Task<PeriodVolumeView> DecideAsync(Guid id, long version, bool confirm, string reason, AccessCommandKey key,
        CancellationToken cancellationToken) => ExecuteAsync("decidePeriodVolume", id, null, key, async (actor, at, point, target) =>
    {
        var view = target!;
        var volume = await LoadAsync(view, version, cancellationToken);
        if (view.State != ObservationState.Pending)
            throw new AccessCommandException("invalidState", "Only a pending revision can be decided.");
        var change = new ChangeContext(actor, at, version, reason);
        if (confirm)
        {
            var previous = volume.Active;
            await ValidateAsync(point, new Period(view.From, view.To), view.UnitId, [], cancellationToken);
            volume.Confirm(view.Estimated, change);
            invalidations.StageVolume(volume, previous, at);
        }
        else
            volume.Reject(change);
        return id;
    }, cancellationToken);

    private Task<PeriodVolumeView> ExecuteAsync(string operation, Guid? id, Guid? pointId, AccessCommandKey key,
        Func<Guid, DateTimeOffset, MeteringPointView, PeriodVolumeView?, Task<Guid>> command, CancellationToken cancellationToken)
    {
        var actor = branchAccess.ActorId();
        var at = branchAccess.ReadTime();
        var decision = operation == "decidePeriodVolume";
        BranchSecurity? grants = null;
        PeriodVolumeView? target = null;
        MeteringPointView? point = null;
        return store.ExecuteAsync(actor, operation, id, key, at, async () =>
        {
            grants = await access.AuthorizeAsync(decision ? "metering.approve" : "metering.write",
                role => !decision || role != Role.Employee, cancellationToken);
            if (id is { } revisionId)
                target = await FindAsync(revisionId, grants, at, cancellationToken);
            var authorizedPoint = target?.PointId ?? pointId!.Value;
            point = await points.FindAsync(authorizedPoint, grants, at, cancellationToken) ?? throw NotFound();
            if (operation == "correctPeriodVolume" && target is { } view
                && (view.AuthorId != actor || view.State is ObservationState.Accepted or ObservationState.Estimated))
            {
                var elevated = await access.AuthorizeAsync("metering.write", role => role != Role.Employee, cancellationToken,
                    required: false);
                if (await points.FindAsync(authorizedPoint, elevated, at, cancellationToken) is null)
                    throw new AccessCommandException("permissionDenied", "Employees can correct only their own unconfirmed direct volumes.");
            }
        }, async () =>
        {
            try
            {
                var revision = await command(actor, at, point!, target);
                await unitOfWork.CommitAsync(cancellationToken);
                return await FindAsync(revision, grants!, at, cancellationToken);
            }
            catch (DomainException e) when (e.Code is "overlappingPeriod" or "invalidVolumeRevision" or "separationOfDuties" or "noPendingRevision")
            {
                throw new AccessCommandException(e.Code, e.Message);
            }
            catch (DomainException e)
            {
                throw new AccessCommandException("invalidMeteringData", e.Message);
            }
        }, cancellationToken);
    }

    private async Task ValidateAsync(MeteringPointView point, Period period, Guid unitId, Guid[] files,
        CancellationToken cancellationToken)
    {
        if (!await points.LinksAvailableAsync(point.ResourceId, unitId, cancellationToken))
            throw new AccessCommandException("invalidMeteringData", "The volume unit does not match the point's resource.");
        foreach (var branchId in point.BranchIds)
        {
            var branch = await branches.FindAsync(branchId, cancellationToken) ?? throw NotFound();
            var first = branch.Parameters.Entries[0].Period.From;
            var end = branch.Parameters.Entries[^1].Period.To;
            Rules.Require(period.From >= first && (end is null || period.To <= end), "outsideBranchLifetime",
                "The period must be inside every recipient branch's operating lifetime.");
        }
        if (!await points.FilesAvailableAsync(point.Id, files, cancellationToken))
            throw new AccessCommandException("resourceNotFound", "A ready attachment is unavailable for the metering point.");
    }

    private async Task<PeriodObservation> LoadAsync(PeriodVolumeView view, long version, CancellationToken cancellationToken)
    {
        var volume = await observations.FindAsync(view.ObservationId, cancellationToken) ?? throw NotFound();
        if (volume.Version != version)
            throw new AccessCommandException("versionConflict", "Direct volume version changed.", volume.Version);
        if (volume.Archived) throw new AccessCommandException("invalidState", "The direct volume is archived.");
        return volume;
    }

    private async Task<PeriodVolumeView> FindAsync(Guid id, BranchSecurity grants, DateTimeOffset at, CancellationToken cancellationToken) =>
        await store.FindAsync(id, grants, at, cancellationToken) ?? throw NotFound();

    private static AccessCommandException NotFound() => new("resourceNotFound", "Direct volume or metering point was not found.");
}
