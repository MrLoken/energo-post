using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Calculation;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Metering;

namespace Energo.Application.Modules.Metering;

public sealed record InstalledRegisterView(Guid Id, string Name, string Zone, Guid UnitId, decimal? Modulus);
public sealed record InstallationInput(Guid PointId, Guid MeterId, DateTimeOffset InstalledAt, decimal Coefficient,
    InstalledRegisterView[] Registers, IReadOnlyDictionary<Guid, decimal> InitialValues);
public sealed record InstallationView(Guid Id, long Version, Guid PointId, Guid MeterId, DateTimeOffset InstalledAt, DateTimeOffset? RemovedAt,
    decimal Coefficient, InstalledRegisterView[] Registers, IReadOnlyDictionary<Guid, decimal> InitialValues,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);
public sealed record RemovalInput(DateTimeOffset RemovedAt, IReadOnlyDictionary<Guid, decimal> FinalValues, string Reason);
public sealed record RegisterEventInput(Guid RegisterId, DateTimeOffset OccurredAt, RegisterEventKind Kind, decimal Before,
    decimal After, int RolloverCount, string Reason);
public sealed record InstallationBoundary(bool HasLaterOrPendingReadings, IReadOnlyDictionary<Guid, decimal> AcceptedValues);

public interface IInstallationStore
{
    Task<InstallationView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<InstallationView>> ListAsync(BranchSecurity permissions, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken);
    Task<bool> UnitsCompatibleAsync(Guid resourceId, Guid[] unitIds, CancellationToken cancellationToken);
    Task<bool> RegisterIdsInUseAsync(Guid[] ids, CancellationToken cancellationToken);
    Task<InstallationBoundary> BoundaryAsync(Guid installationId, DateTimeOffset end, CancellationToken cancellationToken);
    Task<InstallationView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<InstallationView>> command, CancellationToken cancellationToken);
}

public sealed class InstallationService(IInstallationStore store, IMeteringPointStore points, IMeterStore meters,
    IBranchStore branchStore, BranchDirectory branchAccess, MeteringAccess access, IAggregateRepository<Installation> installations,
    IAggregateRepository<MeteringPoint> pointRepository, IAggregateRepository<Reading> readings, IReadingStore readingStore, IUnitOfWork unitOfWork,
    DirectoryCursor cursor, ICurrentActor actor, CalculationInvalidations invalidations)
{
    public Task<DirectoryPage<InstallationView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var at = branchAccess.ReadTime();
            var permissions = await access.AuthorizeAsync(false, cancellationToken);
            var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                directory = "installations", actor = branchAccess.ActorId(), filters, permissions.Version
            })));
            var current = token is null ? null : cursor.Read(token, binding, at);
            var water = current?.HighWater ?? await store.HighWaterAsync(cancellationToken);
            var items = await store.ListAsync(permissions, filters, water, current?.After, at, cancellationToken);
            var next = items.Count > filters.Limit
                ? cursor.Write(water, new(items[filters.Limit - 1].CreatedAt, items[filters.Limit - 1].Id),
                    current?.ExpiresAt ?? at.AddDays(1), binding)
                : null;
            return new DirectoryPage<InstallationView>(items.Take(filters.Limit).ToArray(), next);
        }, cancellationToken);

    public Task<InstallationView> GetAsync(Guid id, CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var permissions = await access.AuthorizeAsync(false, cancellationToken);
            return await FindAsync(id, permissions, branchAccess.ReadTime(), cancellationToken);
        }, cancellationToken);

    public Task<InstallationView> CreateAsync(InstallationInput input, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("createInstallation", null, input, key, null,
            (time, actorId, permissions) => StageInstallationAsync(input, time, actorId, permissions,
                "Installation created", cancellationToken), cancellationToken);

    public Task<InstallationView> RemoveAsync(Guid id, long version, RemovalInput input, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("removeInstallation", id, null, key, version, async (at, actorId, _) =>
        {
            var installation = await LoadAsync(id, version, cancellationToken);
            await StageRemovalAsync(installation, input, at, actorId, replacing: false, cancellationToken);
            return id;
        }, cancellationToken);

    public Task<InstallationView> ReplaceAsync(Guid id, long version, RemovalInput input, InstallationInput next,
        AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("replaceInstallation", id, next, key, version, async (at, actorId, permissions) =>
        {
            var prior = await LoadAsync(id, version, cancellationToken);
            if (prior.PointId != next.PointId || input.RemovedAt != next.InstalledAt)
                throw new AccessCommandException("invalidMeteringData", "Replacement must use the same point and the removal boundary.");

            await StageRemovalAsync(prior, input, at, actorId, replacing: true, cancellationToken);
            return await StageInstallationAsync(next, at, actorId, permissions, input.Reason, cancellationToken);
        }, cancellationToken);

    public Task<InstallationView> RecordEventAsync(Guid id, long version, RegisterEventInput input, AccessCommandKey key,
        CancellationToken cancellationToken) =>
        ExecuteAsync("recordRegisterEvent", id, null, key, version, async (at, actorId, _) =>
        {
            var installation = await LoadAsync(id, version, cancellationToken);
            var entry = new RegisterEvent(input.RegisterId, input.OccurredAt, input.Kind, input.Before, input.After, input.RolloverCount);
            installation.RecordEvent(entry, new(actorId, at, version, input.Reason));
            invalidations.StageRegisterBoundary(installation.PointId, entry.RegisterId, entry.At, at);
            return id;
        }, cancellationToken);

    public Task<InstallationView> ChangeCoefficientAsync(Guid id, long version, DateTimeOffset effectiveAt, decimal coefficient,
        string reason, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("changeCoefficient", id, null, key, version, async (at, actorId, _) =>
        {
            var installation = await LoadAsync(id, version, cancellationToken);
            var affectsConsumption = installation.Coefficient.Entries.Any(x => x.Value != coefficient &&
                (x.Period.To is null || x.Period.To > effectiveAt));
            installation.ChangeCoefficient(effectiveAt, coefficient, new(actorId, at, version, reason));
            if (affectsConsumption) invalidations.StageCoefficient(installation, effectiveAt, at);
            return id;
        }, cancellationToken);

    private Task<InstallationView> ExecuteAsync(string operation, Guid? id, InstallationInput? input, AccessCommandKey key,
        long? version, Func<DateTimeOffset, Guid, BranchSecurity, Task<Guid>> command, CancellationToken cancellationToken)
    {
        var actorId = branchAccess.ActorId();
        var at = branchAccess.ReadTime();
        BranchSecurity? permissions = null;
        return store.ExecuteAsync(actorId, operation, id, key, at, async () =>
        {
            permissions = await access.AuthorizeAsync(true, cancellationToken);
            if (id is { } target) await FindAsync(target, permissions, at, cancellationToken);
            if (input is not null)
            {
                if (await points.FindAsync(input.PointId, permissions, at, cancellationToken) is null
                    || await meters.FindAsync(input.MeterId, permissions, at, cancellationToken) is null)
                    throw NotFound();
            }
        }, async () =>
        {
            try
            {
                var resultId = await command(at, actorId, permissions!);
                await unitOfWork.CommitAsync(cancellationToken);
                return await FindAsync(resultId, permissions!, at, cancellationToken);
            }
            catch (DomainException e) when (e.Code is "overlappingPeriod" or "duplicateObservation" or "duplicateRegisterEvent" or "registerAlreadyInstalled")
            {
                throw new AccessCommandException(e.Code, e.Message);
            }
            catch (DomainException e) when (e.Code == "versionConflict" && version is not null)
            {
                throw new AccessCommandException("versionConflict", e.Message);
            }
            catch (DomainException e)
            {
                throw new AccessCommandException("invalidMeteringData", e.Message);
            }
        }, cancellationToken);
    }

    private async Task<Guid> StageInstallationAsync(InstallationInput input, DateTimeOffset at, Guid actorId, BranchSecurity permissions,
        string reason, CancellationToken cancellationToken)
    {
        var point = await pointRepository.FindAsync(input.PointId, cancellationToken) ?? throw NotFound();
        var meter = await meters.FindAsync(input.MeterId, permissions, at, cancellationToken) ?? throw NotFound();
        if (point.Archived || meter.Archived)
            throw new AccessCommandException("invalidState", "The meter or metering point is archived.");
        if (point.ResourceId != meter.ResourceId || !await store.UnitsCompatibleAsync(point.ResourceId,
            input.Registers.Select(x => x.UnitId).Distinct().ToArray(), cancellationToken))
            throw new AccessCommandException("invalidMeteringData", "The meter, point and register units must use a compatible resource.");
        if (!point.Source.Entries.Any(x => x.Period.Contains(input.InstalledAt)))
            throw new AccessCommandException("invalidMeteringData", "The installation date is outside the point lifetime.");
        if (await store.RegisterIdsInUseAsync(input.Registers.Select(x => x.Id).ToArray(), cancellationToken))
            throw new AccessCommandException("registerAlreadyInstalled", "Register identities cannot be reused.");

        var registers = input.Registers.Select(x => new RegisterDefinition(x.Id, x.Zone, x.Modulus, x.Name, x.UnitId));
        var installation = new Installation(Guid.NewGuid(), input.MeterId, input.PointId, input.InstalledAt,
            input.Coefficient, input.InitialValues, registers);
        installations.Add(installation, new(actorId, at, 1, reason));
        foreach (var (register, value) in installation.InitialValues)
            AddBoundaryReading(installation, register, value, input.InstalledAt, at, actorId, reason);
        return installation.Id;
    }

    private async Task StageRemovalAsync(Installation installation, RemovalInput input, DateTimeOffset at, Guid actorId, bool replacing,
        CancellationToken cancellationToken)
    {
        installation.Remove(input.RemovedAt, input.FinalValues, new(actorId, at, installation.Version, input.Reason), replacing);
        var boundary = await store.BoundaryAsync(installation.Id, input.RemovedAt, cancellationToken);
        if (boundary.HasLaterOrPendingReadings || boundary.AcceptedValues.Any(x => input.FinalValues[x.Key] != x.Value))
            throw new AccessCommandException("invalidState", "Existing readings conflict with the removal boundary.");
        foreach (var (register, value) in input.FinalValues)
            if (!boundary.AcceptedValues.ContainsKey(register))
            {
                var neighbors = await readingStore.NeighborsAsync(register, null, input.RemovedAt, cancellationToken);
                var previous = neighbors.Where(x => x.At < input.RemovedAt).OrderByDescending(x => x.At).FirstOrDefault()
                    ?? new ReadingSample(installation.Period.From, installation.InitialValues[register]);
                if (!RegisterConsumption.IsPhysicalInterval(installation, register, previous.At, previous.Value, input.RemovedAt, value))
                    throw new AccessCommandException("invalidReadingChain", "The final reading requires a valid reset/rollover or a corrected value.");
                AddBoundaryReading(installation, register, value, input.RemovedAt, at, actorId, input.Reason);
            }
            else
                invalidations.StageRegisterBoundary(installation.PointId, register, input.RemovedAt, at);
    }

    private void AddBoundaryReading(Installation installation, Guid register, decimal value, DateTimeOffset measuredAt,
        DateTimeOffset at, Guid actorId, string reason)
    {
        var source = actor.IntegrationTokenId is null ? ObservationSource.Manual : ObservationSource.Integration;
        var reading = new Reading(Guid.NewGuid(), installation.Id, register, measuredAt, installation.Period, value, source,
            actorId, at, false);
        readings.Add(reading, new(actorId, at, 1, reason));
        invalidations.StageReading(installation, reading, null, at);
    }

    private async Task<Installation> LoadAsync(Guid id, long expected, CancellationToken cancellationToken)
    {
        var installation = await installations.FindAsync(id, cancellationToken) ?? throw NotFound();
        if (installation.Version != expected)
            throw new AccessCommandException("versionConflict", "Installation version changed.", installation.Version);
        if (installation.Archived) throw new AccessCommandException("invalidState", "The installation is archived.");
        return installation;
    }

    private async Task<InstallationView> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken) =>
        await store.FindAsync(id, permissions, at, cancellationToken) ?? throw NotFound();

    private static AccessCommandException NotFound() => new("resourceNotFound", "Installation, point, or meter is outside the accessible scope.");
}
