using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Metering;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Calculation;

namespace Energo.Application.Modules.Calculation;

public sealed record TariffInput(string Name, Guid ResourceId, Guid UnitId, string Zone, decimal Rate, VatMode VatMode, decimal VatRate);
public sealed record TariffView(Guid Id, long Version, string Name, Guid ResourceId, Guid UnitId, string Zone, decimal Rate,
    int VatMode, decimal VatRate, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public interface ITariffStore
{
    Task<TariffView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<TariffView>> ListAsync(DirectoryFilters filters, BranchSecurity permissions, long water,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken);
    Task<bool> CoversAssignmentsAsync(Guid tariffId, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken);
    Task<bool> InUseAsync(Guid id, DateTimeOffset at, CancellationToken cancellationToken);
    Task<TariffView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<TariffView>> command, CancellationToken cancellationToken);
}

public sealed class TariffService(ITariffStore store, IMeteringPointStore units, IBranchStore branchStore,
    BranchDirectory branchAccess, ScopedRoleAccess access, IAggregateRepository<Tariff> tariffs, IUnitOfWork unitOfWork, DirectoryCursor cursor)
{
    public Task<DirectoryPage<TariffView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var now = branchAccess.ReadTime();
            var grants = await AuthorizeAsync(false, cancellationToken);
            var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                directory = "tariffs", actor = branchAccess.ActorId(), filters, grants.Version
            })));
            var current = token is null ? null : cursor.Read(token, binding, now);
            var water = current?.HighWater ?? await store.HighWaterAsync(cancellationToken);
            var items = await store.ListAsync(filters, grants, water, current?.After, now, cancellationToken);
            var limit = filters.Limit;
            var next = items.Count > limit ? cursor.Write(water, new(items[limit - 1].CreatedAt, items[limit - 1].Id),
                current?.ExpiresAt ?? now.AddDays(1), binding) : null;
            return new DirectoryPage<TariffView>(items.Take(limit).ToArray(), next);
        }, cancellationToken);

    public Task<TariffView> GetAsync(Guid id, CancellationToken cancellationToken) => branchStore.ReadSnapshotAsync(async () =>
        await FindAsync(id, await AuthorizeAsync(false, cancellationToken), branchAccess.ReadTime(), cancellationToken),
        cancellationToken);

    public Task<TariffView> CreateAsync(TariffInput input, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("createTariff", null, key, async (actor, at) =>
        {
            if (!await units.LinksAvailableAsync(input.ResourceId, input.UnitId, cancellationToken))
                throw new AccessCommandException("invalidMeteringData", "The tariff unit must be compatible with the active resource.");
            try
            {
                var rate = new TariffRate(input.ResourceId, input.UnitId, input.Zone, input.Rate, input.VatMode, input.VatRate);
                var tariff = new Tariff(Guid.NewGuid(), input.Name, [rate], published: true);
                tariffs.Add(tariff, new(actor, at, 1, "Tariff created"));
                return tariff.Id;
            }
            catch (DomainException e)
            {
                throw new AccessCommandException("invalidMeteringData", e.Message);
            }
        }, cancellationToken);

    public Task<TariffView> ArchiveAsync(Guid id, long version, string reason, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("archiveTariff", id, key, async (actor, at) =>
        {
            var tariff = await tariffs.FindAsync(id, cancellationToken) ?? throw NotFound();
            if (tariff.Version != version) throw new AccessCommandException("versionConflict", "Tariff version changed.", tariff.Version);
            if (tariff.Archived || await store.InUseAsync(id, at, cancellationToken))
                throw new AccessCommandException("invalidState", "The tariff is archived or still has a current or scheduled assignment.");
            tariff.Retire(new(actor, at, version, reason));
            return id;
        }, cancellationToken);

    private Task<TariffView> ExecuteAsync(string operation, Guid? id, AccessCommandKey key,
        Func<Guid, DateTimeOffset, Task<Guid>> command, CancellationToken cancellationToken)
    {
        var actor = branchAccess.ActorId();
        var at = branchAccess.ReadTime();
        BranchSecurity? grants = null;
        return store.ExecuteAsync(actor, operation, id, key, at, async () =>
        {
            grants = await AuthorizeAsync(true, cancellationToken);
            if (id is { } tariffId)
            {
                await FindAsync(tariffId, grants, at, cancellationToken);
                if (!await store.CoversAssignmentsAsync(tariffId, grants, at, cancellationToken))
                    throw NotFound();
            }
        }, async () =>
        {
            var tariff = await command(actor, at);
            await unitOfWork.CommitAsync(cancellationToken);
            return await FindAsync(tariff, grants!, at, cancellationToken);
        }, cancellationToken);
    }

    private Task<BranchSecurity> AuthorizeAsync(bool write, CancellationToken cancellationToken) =>
        access.AuthorizeAsync(write ? "calculation.write" : "calculation.read",
            role => !write || role is Role.Operations or Role.RegionalManager or Role.Administrator, cancellationToken);

    private async Task<TariffView> FindAsync(Guid id, BranchSecurity grants, DateTimeOffset at, CancellationToken cancellationToken) =>
        await store.FindAsync(id, grants, at, cancellationToken) ?? throw NotFound();

    private static AccessCommandException NotFound() => new("resourceNotFound", "Tariff was not found.");
}
