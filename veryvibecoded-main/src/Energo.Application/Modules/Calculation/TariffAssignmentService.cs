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

namespace Energo.Application.Modules.Calculation;

public sealed record TariffAssignmentInput(Guid PointId, Guid TariffId, EffectivePeriod Period, string Reason);
public sealed record TariffAssignmentView(Guid Id, long Version, Guid PointId, Guid TariffId, string Zone, DateTimeOffset From,
    DateTimeOffset? To, string Reason, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public interface ITariffAssignmentStore
{
    Task<TariffAssignmentView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<TariffAssignmentView>> ListAsync(DirectoryFilters filters, BranchSecurity permissions, long water,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken);
    Task<bool> ZoneCompatibleAsync(Guid pointId, string zone, EffectivePeriod period, CancellationToken cancellationToken);
    Task<TariffAssignmentView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<TariffAssignmentView>> command, CancellationToken cancellationToken);
}

public sealed class TariffAssignmentService(ITariffAssignmentStore store, ITariffStore tariffs, IMeteringPointStore points,
    IBranchStore branchStore, BranchDirectory branchAccess, ScopedRoleAccess access, IAggregateRepository<MeteringPoint> pointRepository,
    IAggregateRepository<TariffAssignmentRevision> assignments, IUnitOfWork unitOfWork, DirectoryCursor cursor,
    CalculationInvalidations invalidations)
{
    public Task<DirectoryPage<TariffAssignmentView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var now = branchAccess.ReadTime();
            var grants = await AuthorizeAsync(false, cancellationToken);
            var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                directory = "tariffAssignments", actor = branchAccess.ActorId(), filters, grants.Version
            })));
            var current = token is null ? null : cursor.Read(token, binding, now);
            var water = current?.HighWater ?? await store.HighWaterAsync(cancellationToken);
            var items = await store.ListAsync(filters, grants, water, current?.After, now, cancellationToken);
            var limit = filters.Limit;
            var next = items.Count > limit ? cursor.Write(water, new(items[limit - 1].CreatedAt, items[limit - 1].Id),
                current?.ExpiresAt ?? now.AddDays(1), binding) : null;
            return new DirectoryPage<TariffAssignmentView>(items.Take(limit).ToArray(), next);
        }, cancellationToken);

    public Task<TariffAssignmentView> GetAsync(Guid id, CancellationToken cancellationToken) => branchStore.ReadSnapshotAsync(async () =>
        await FindAsync(id, await AuthorizeAsync(false, cancellationToken), branchAccess.ReadTime(), cancellationToken),
        cancellationToken);

    public Task<TariffAssignmentView> CreateAsync(TariffAssignmentInput input, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("createTariffAssignment", null, input, key, async (actor, at, tariff) =>
        {
            var point = await ValidateAsync(input, tariff!, cancellationToken);
            var created = Build(input, point.ResourceId, tariff!.Zone);
            assignments.Add(created, new(actor, at, 1, input.Reason));
            invalidations.StageTariffAssignment(created.Assignment, at);
            return created.Id;
        }, cancellationToken);

    public Task<TariffAssignmentView> CorrectAsync(Guid id, long version, TariffAssignmentInput input, string reason,
        AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("correctTariffAssignment", id, input, key, async (actor, at, tariff) =>
        {
            var old = await LoadAsync(id, version, cancellationToken);
            if (old.Assignment.PointId != input.PointId || old.Assignment.Zone != tariff!.Zone)
                throw new AccessCommandException("immutableField", "A tariff correction must keep the assigned point and zone.");
            var point = await ValidateAsync(input, tariff, cancellationToken);
            foreach (var fragment in old.Correct(input.Period, new(actor, at, version, reason)))
                assignments.Add(fragment, new(actor, at, 1, reason));
            var replacement = Build(input, point.ResourceId, tariff.Zone, id);
            assignments.Add(replacement, new(actor, at, 1, reason));
            invalidations.StageTariffAssignment(replacement.Assignment, at);
            return replacement.Id;
        }, cancellationToken);

    public Task<TariffAssignmentView> ArchiveAsync(Guid id, long version, string reason, AccessCommandKey key,
        CancellationToken cancellationToken) => ExecuteAsync("archiveTariffAssignment", id, null, key, async (actor, at, _) =>
    {
        var existing = await LoadAsync(id, version, cancellationToken);
        existing.Retire(new(actor, at, version, reason));
        invalidations.StageTariffAssignment(existing.Assignment, at);
        return id;
    }, cancellationToken);

    private Task<TariffAssignmentView> ExecuteAsync(string operation, Guid? id, TariffAssignmentInput? input,
        AccessCommandKey key, Func<Guid, DateTimeOffset, TariffView?, Task<Guid>> command, CancellationToken cancellationToken)
    {
        var actor = branchAccess.ActorId();
        var at = branchAccess.ReadTime();
        BranchSecurity? grants = null;
        TariffView? tariff = null;
        return store.ExecuteAsync(actor, operation, id, key, at, async () =>
        {
            grants = await AuthorizeAsync(true, cancellationToken);
            if (id is { } assignmentId) await FindAsync(assignmentId, grants, at, cancellationToken);
            if (input is not null)
            {
                if (await points.FindAsync(input.PointId, grants, at, cancellationToken) is null) throw NotFound();
                tariff = await tariffs.FindAsync(input.TariffId, grants, at, cancellationToken) ?? throw NotFound();
            }
        }, async () =>
        {
            try
            {
                var result = await command(actor, at, tariff);
                await unitOfWork.CommitAsync(cancellationToken);
                return await FindAsync(result, grants!, at, cancellationToken);
            }
            catch (DomainException e) when (e.Code == "overlappingPeriod")
            {
                throw new AccessCommandException(e.Code, e.Message);
            }
            catch (DomainException e) when (e.Code == "invalidAssignmentPeriod")
            {
                throw new AccessCommandException("invalidMeteringData", e.Message);
            }
        }, cancellationToken);
    }

    private async Task<MeteringPoint> ValidateAsync(TariffAssignmentInput input, TariffView tariff, CancellationToken cancellationToken)
    {
        var point = await pointRepository.FindAsync(input.PointId, cancellationToken) ?? throw NotFound();
        if (point.Archived || tariff.Archived)
            throw new AccessCommandException("invalidState", "The selected tariff or metering point is archived.");
        if (tariff.ResourceId != point.ResourceId || !await points.LinksAvailableAsync(point.ResourceId, tariff.UnitId, cancellationToken)
            || !await store.ZoneCompatibleAsync(point.Id, tariff.Zone, input.Period, cancellationToken))
            throw new AccessCommandException("invalidMeteringData", "The tariff resource, unit and zone must be compatible with the point.");
        var operating = new EffectivePeriod(point.Source.Entries[0].Period.From, point.Source.Entries[^1].Period.To);
        if (!operating.Contains(input.Period))
            throw new AccessCommandException("invalidMeteringData", "The assignment must be within the point's operating period.");
        return point;
    }

    private async Task<TariffAssignmentRevision> LoadAsync(Guid id, long expected, CancellationToken cancellationToken)
    {
        var current = await assignments.FindAsync(id, cancellationToken) ?? throw NotFound();
        if (current.Version != expected)
            throw new AccessCommandException("versionConflict", "Tariff assignment version changed.", current.Version);
        if (current.Archived) throw new AccessCommandException("invalidState", "The tariff assignment is archived.");
        return current;
    }

    private Task<BranchSecurity> AuthorizeAsync(bool write, CancellationToken cancellationToken) =>
        access.AuthorizeAsync(write ? "calculation.write" : "calculation.read",
            role => !write || role is Role.Operations or Role.RegionalManager or Role.Administrator, cancellationToken);

    private static TariffAssignmentRevision Build(TariffAssignmentInput input, Guid resourceId, string zone, Guid? previous = null) =>
        new(new(Guid.NewGuid(), input.PointId, input.TariffId, resourceId, zone, input.Period), input.Reason, previous);

    private async Task<TariffAssignmentView> FindAsync(Guid id, BranchSecurity grants, DateTimeOffset at, CancellationToken cancellationToken) =>
        await store.FindAsync(id, grants, at, cancellationToken) ?? throw NotFound();

    private static AccessCommandException NotFound() => new("resourceNotFound", "Tariff assignment, tariff or metering point was not found.");
}
