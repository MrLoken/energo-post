using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Calculation;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Metering;

namespace Energo.Application.Modules.Metering;

public sealed record ReadingExternalId(string Source, string Value);
public sealed record ReadingInput(Guid InstallationId, Guid RegisterId, DateTimeOffset MeasuredAt, decimal Value,
    ObservationSource Source, string? SourceReference, Guid[] FileIds, ReadingExternalId[] ExternalIds);
public sealed record ReadingCorrection(DateTimeOffset MeasuredAt, decimal Value, string Reason, Guid[] FileIds);
public sealed record ReadingFilters(DirectoryFilters Directory, Guid? InstallationId, Guid? RegisterId,
    DateTimeOffset? From, DateTimeOffset? To, ObservationState? State);
public sealed record ReadingView(Guid Id, Guid ReadingId, long Version, Guid InstallationId, Guid RegisterId,
    DateTimeOffset MeasuredAt, decimal Value, ObservationSource Source, string? SourceReference, Guid[] FileIds, ReadingExternalId[] ExternalIds,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived, ObservationState State, int Number, Guid? SupersedesId,
    string? Reason, Guid AuthorId);
public sealed record ReadingSample(DateTimeOffset At, decimal Value);

public interface IReadingStore
{
    Task<ReadingView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<ReadingView>> ListAsync(ReadingFilters filters, BranchSecurity permissions, long water,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken);
    Task<IReadOnlyList<ReadingSample>> NeighborsAsync(Guid registerId, Guid? excludedReading, DateTimeOffset measuredAt,
        CancellationToken cancellationToken, bool includeBoundaryInNext = false);
    Task<DateTimeOffset?> LatestAcceptedAtAsync(Guid installationId, CancellationToken cancellationToken);
    void StageExternalIds(Guid readingId, ReadingExternalId[] externalIds);
    Task<ReadingView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<ReadingView>> command, CancellationToken cancellationToken);
}

public sealed class ReadingService(IReadingStore store, IInstallationStore installations, IMeteringPointStore points, IBranchStore branchStore,
    BranchDirectory branchAccess, MeteringAccess access, IAggregateRepository<Reading> readings,
    IAggregateRepository<Installation> installationRepository, IAggregateRepository<MeteringPoint> pointRepository,
    PublishedReadingThresholds thresholds, CalculationInvalidations invalidations, IUnitOfWork unitOfWork, DirectoryCursor cursor)
{
    public Task<DirectoryPage<ReadingView>> ListAsync(ReadingFilters filters, string? token, CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var now = branchAccess.ReadTime();
            var grants = await access.AuthorizeAsync(false, cancellationToken);
            var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                directory = "readings", actor = branchAccess.ActorId(), filters, grants.Version
            })));
            var current = token is null ? null : cursor.Read(token, binding, now);
            var water = current?.HighWater ?? await store.HighWaterAsync(cancellationToken);
            var items = await store.ListAsync(filters, grants, water, current?.After, now, cancellationToken);
            var limit = filters.Directory.Limit;
            var next = items.Count > limit ? cursor.Write(water, new(items[limit - 1].CreatedAt, items[limit - 1].Id),
                current?.ExpiresAt ?? now.AddDays(1), binding) : null;
            return new DirectoryPage<ReadingView>(items.Take(limit).ToArray(), next);
        }, cancellationToken);

    public Task<ReadingView> GetAsync(Guid id, CancellationToken cancellationToken) => branchStore.ReadSnapshotAsync(async () =>
        await FindAsync(id, await access.AuthorizeAsync(false, cancellationToken), branchAccess.ReadTime(), cancellationToken),
        cancellationToken);

    public Task<ReadingView> CreateAsync(ReadingInput input, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("createReading", null, input.InstallationId, key, async (actor, at, installation, _) =>
        {
            await ValidateAsync(installation, input.RegisterId, input.MeasuredAt, input.Value, input.FileIds, at, cancellationToken);
            var acceptable = await ValidateChainAsync(installation, input.RegisterId, input.MeasuredAt, input.Value, null,
                applyThreshold: true, cancellationToken);
            var reading = new Reading(Guid.NewGuid(), installation.Id, input.RegisterId, input.MeasuredAt, installation.Period,
                input.Value, input.Source, actor, at, !acceptable, sourceReference: input.SourceReference, fileIds: input.FileIds);
            readings.Add(reading, new(actor, at, 1, "Initial observation"));
            invalidations.StageReading(installation, reading, null, at);
            store.StageExternalIds(reading.Id, input.ExternalIds);
            return reading.Id;
        }, cancellationToken);

    public Task<ReadingView> CorrectAsync(Guid id, long version, ReadingCorrection input, AccessCommandKey key,
        CancellationToken cancellationToken) => ExecuteAsync("correctReading", id, null, key, async (actor, at, installation, target) =>
    {
        var view = target!;
        var reading = await LoadAsync(view, version, cancellationToken);
        var previous = reading.Active;
        await ValidateAsync(installation, reading.RegisterId, input.MeasuredAt, input.Value, input.FileIds, at, cancellationToken);
        var acceptable = await ValidateChainAsync(installation, reading.RegisterId, input.MeasuredAt, input.Value, reading.Id,
            applyThreshold: true, cancellationToken);
        reading.CorrectAt(input.MeasuredAt, input.Value, view.Source, !acceptable, false, new(actor, at, version, input.Reason),
            input.FileIds, view.Number);
        invalidations.StageReading(installation, reading, previous, at);
        return reading.Revisions[^1].Id!.Value;
    }, cancellationToken);

    public Task<ReadingView> DecideAsync(Guid id, long version, bool confirm, string reason, AccessCommandKey key,
        CancellationToken cancellationToken) => ExecuteAsync("decideReading", id, null, key, async (actor, at, installation, target) =>
    {
        var view = target!;
        var reading = await LoadAsync(view, version, cancellationToken);
        if (view.State != ObservationState.Pending)
            throw new AccessCommandException("invalidState", "Only a pending revision can be decided.");
        var change = new ChangeContext(actor, at, version, reason);
        if (confirm)
        {
            var previous = reading.Active;
            await ValidateAsync(installation, reading.RegisterId, view.MeasuredAt, view.Value, [], at, cancellationToken);
            var physical = await ValidateChainAsync(installation, reading.RegisterId, view.MeasuredAt, view.Value, reading.Id,
                applyThreshold: false, cancellationToken);
            reading.Confirm(false, physical, change);
            invalidations.StageReading(installation, reading, previous, at);
        }
        else
            reading.Reject(change);
        return id;
    }, cancellationToken);

    private Task<ReadingView> ExecuteAsync(string operation, Guid? id, Guid? installationId, AccessCommandKey key,
        Func<Guid, DateTimeOffset, Installation, ReadingView?, Task<Guid>> command, CancellationToken cancellationToken)
    {
        var actor = branchAccess.ActorId();
        var at = branchAccess.ReadTime();
        var decision = operation == "decideReading";
        BranchSecurity? grants = null;
        ReadingView? target = null;
        return store.ExecuteAsync(actor, operation, id, key, at, async () =>
        {
            grants = await access.AuthorizeAsync(decision ? "metering.approve" : "metering.write",
                role => !decision || role != Role.Employee, cancellationToken);
            if (id is { } revisionId)
            {
                target = await FindAsync(revisionId, grants, at, cancellationToken);
                if (operation == "correctReading")
                {
                    var elevated = await access.AuthorizeAsync("metering.write", role => role != Role.Employee, cancellationToken,
                        required: false);
                    if (await installations.FindAsync(target.InstallationId, elevated, at, cancellationToken) is null
                        && (target.AuthorId != actor || target.State == ObservationState.Accepted || target.State == ObservationState.Estimated))
                        throw new AccessCommandException("permissionDenied", "Employees can correct only their own unconfirmed readings.");
                }
            }
            else if (await installations.FindAsync(installationId!.Value, grants, at, cancellationToken) is null)
                throw NotFound();
        }, async () =>
        {
            try
            {
                var installed = await installationRepository.FindAsync(target?.InstallationId ?? installationId!.Value, cancellationToken)
                    ?? throw NotFound();
                var revision = await command(actor, at, installed, target);
                await unitOfWork.CommitAsync(cancellationToken);
                return await FindAsync(revision, grants!, at, cancellationToken);
            }
            catch (DomainException e) when (e.Code == "separationOfDuties")
            {
                throw new AccessCommandException("differentActorRequired", e.Message);
            }
            catch (DomainException e) when (e.Code is "duplicateObservation" or "invalidReadingRevision"
                or "invalidReadingChain" or "noPendingRevision")
            {
                throw new AccessCommandException(e.Code, e.Message);
            }
            catch (DomainException e)
            {
                throw new AccessCommandException("invalidMeteringData", e.Message);
            }
        }, cancellationToken);
    }

    private async Task ValidateAsync(Installation installation, Guid registerId, DateTimeOffset measuredAt, decimal value,
        Guid[] files, DateTimeOffset now, CancellationToken cancellationToken)
    {
        Rules.Require(installation.InitialValues.ContainsKey(registerId), "foreignRegister", "The register does not belong to the installation.");
        Rules.Require(installation.Period.Contains(measuredAt) || installation.Period.To == measuredAt,
            "outsideInstallation", "The reading is outside the installation period.");
        Rules.Require(measuredAt <= now.AddMinutes(5), "futureReading", "The reading is too far in the future.");
        installation.Registers.FirstOrDefault(x => x.Id == registerId)?.ValidateValue(value);
        if (!await points.FilesAvailableAsync(installation.PointId, files, cancellationToken))
            throw new AccessCommandException("resourceNotFound", "A ready attachment is unavailable for the metering point.");
    }

    private async Task<bool> ValidateChainAsync(Installation installation, Guid registerId, DateTimeOffset at, decimal value,
        Guid? exclude, bool applyThreshold, CancellationToken cancellationToken)
    {
        var neighbors = await store.NeighborsAsync(registerId, exclude, at, cancellationToken);
        if (neighbors.Any(x => x.At == at))
            throw new AccessCommandException("duplicateObservation", "An accepted reading exists at that instant.");
        decimal? limit = null;
        if (applyThreshold && neighbors.Count > 0 && !thresholds.IsEmpty
            && installation.Registers.SingleOrDefault(x => x.Id == registerId) is { UnitId: { } unitId } register)
        {
            var point = await pointRepository.FindAsync(installation.PointId, cancellationToken) ?? throw NotFound();
            limit = thresholds.Find(point.ResourceId, register.Zone, unitId);
        }
        foreach (var neighbor in neighbors)
        {
            var increase = neighbor.At < at
                ? RegisterConsumption.PhysicalIncrease(installation, registerId, neighbor.At, neighbor.Value, at, value)
                : RegisterConsumption.PhysicalIncrease(installation, registerId, at, value, neighbor.At, neighbor.Value);
            if (increase is null || (limit is { } maximum && increase.Value > maximum)) return false;
        }
        return true;
    }

    private async Task<Reading> LoadAsync(ReadingView view, long version, CancellationToken cancellationToken)
    {
        var reading = await readings.FindAsync(view.ReadingId, cancellationToken) ?? throw NotFound();
        if (reading.Version != version)
            throw new AccessCommandException("versionConflict", "Reading version changed.", reading.Version);
        if (reading.Archived) throw new AccessCommandException("invalidState", "The reading is archived.");
        return reading;
    }

    private async Task<ReadingView> FindAsync(Guid id, BranchSecurity grants, DateTimeOffset at, CancellationToken cancellationToken) =>
        await store.FindAsync(id, grants, at, cancellationToken) ?? throw NotFound();

    private static AccessCommandException NotFound() => new("resourceNotFound", "Reading or installation was not found.");
}
