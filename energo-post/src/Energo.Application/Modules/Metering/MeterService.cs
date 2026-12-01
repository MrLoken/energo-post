using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Registry;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Metering;

namespace Energo.Application.Modules.Metering;

public sealed record MeterInput(string SerialNumber, string Manufacturer, string Model, Guid ResourceId,
    DateOnly? VerificationDueOn, Guid[] FileIds);
public sealed record MeterView(Guid Id, long Version, string SerialNumber, string Manufacturer, string Model, Guid ResourceId,
    DateOnly? VerificationDueOn, Guid[] FileIds, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);
public sealed record VerificationInput(DateOnly VerifiedOn, DateOnly ValidUntil, VerificationResult Result,
    Guid CertificateFileId, string Reason);
public sealed record VerificationView(Guid Id, long Version, DateOnly VerifiedOn, DateOnly ValidUntil, VerificationResult Result,
    Guid CertificateFileId, string Reason, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public interface IMeterStore
{
    Task<MeterView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<MeterView>> ListAsync(BranchSecurity permissions, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken);
    Task<bool> ActiveResourceAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> HasInstallationAsync(Guid id, DateTimeOffset at, CancellationToken cancellationToken);
    Task<bool> AttachmentsAvailableAsync(Guid[] ids, Guid? meterId, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken);
    Task<bool> MatchesRecipientAsync(Guid id, BranchSecurity permissions, DirectoryFilters filters, DateTimeOffset at,
        CancellationToken cancellationToken);
    Task<MeterView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<MeterView>> command, CancellationToken cancellationToken);
}

public interface IVerificationStore
{
    Task<long> HighWaterAsync(Guid meterId, CancellationToken cancellationToken);
    Task<IReadOnlyList<VerificationView>> ListAsync(Guid meterId, BranchSecurity permissions, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken);
    VerificationView Stage(Guid meterId, VerificationInput input, DateTimeOffset at);
    Task<VerificationView> ExecuteAsync(Guid actorId, Guid meterId, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<VerificationView>> command, CancellationToken cancellationToken);
}

public sealed class MeterService(IMeterStore store, IVerificationStore verifications, IBranchStore branchStore,
    BranchDirectory branchAccess, MeteringAccess access, IAggregateRepository<Meter> meters, IUnitOfWork unitOfWork,
    DirectoryCursor cursor)
{
    public Task<DirectoryPage<MeterView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var at = branchAccess.ReadTime();
            var permissions = await access.AuthorizeAsync(false, cancellationToken);
            return await PageAsync("meters", null, filters, token, permissions, at,
                () => store.HighWaterAsync(cancellationToken),
                (water, after) => store.ListAsync(permissions, filters, water, after, at, cancellationToken),
                item => new(item.CreatedAt, item.Id));
        }, cancellationToken);

    public Task<MeterView> GetAsync(Guid id, CancellationToken cancellationToken) =>
        branchStore.ReadSnapshotAsync(async () =>
        {
            var permissions = await access.AuthorizeAsync(false, cancellationToken);
            return await FindAsync(id, permissions, branchAccess.ReadTime(), cancellationToken);
        }, cancellationToken);

    public Task<MeterView> CreateAsync(MeterInput input, AccessCommandKey key, CancellationToken cancellationToken)
    {
        var actorId = branchAccess.ActorId();
        var at = branchAccess.ReadTime();
        BranchSecurity? permissions = null;
        return store.ExecuteAsync(actorId, "createMeter", null, key, at, async () =>
        {
            permissions = await access.AuthorizeAsync(true, cancellationToken);
            if (!permissions.Scopes.Any(x => x.Kind == ScopeKind.Network))
                throw new AccessCommandException("permissionDenied", "Creating an uninstalled meter requires network scope.");
        }, async () =>
        {
            if (!await store.ActiveResourceAsync(input.ResourceId, cancellationToken)
                || !await store.AttachmentsAvailableAsync(input.FileIds, null, permissions!, at, cancellationToken))
                throw new AccessCommandException("resourceNotFound", "A resource or ready attachment is unavailable.");
            var meter = new Meter(Guid.NewGuid(), input.SerialNumber, input.ResourceId, input.Manufacturer, input.Model,
                input.VerificationDueOn, input.FileIds);
            meters.Add(meter, new(actorId, at, 1, "Meter created"));
            await unitOfWork.CommitAsync(cancellationToken);
            return await FindAsync(meter.Id, permissions!, at, cancellationToken);
        }, cancellationToken);
    }

    public Task<MeterView> ArchiveAsync(Guid id, long version, string reason, AccessCommandKey key, CancellationToken cancellationToken)
    {
        var actorId = branchAccess.ActorId();
        var at = branchAccess.ReadTime();
        BranchSecurity? permissions = null;
        return store.ExecuteAsync(actorId, "archiveMeter", id, key, at, async () =>
        {
            permissions = await access.AuthorizeAsync(true, cancellationToken);
            await FindAsync(id, permissions, at, cancellationToken);
        }, async () =>
        {
            var meter = await LoadAsync(id, version, cancellationToken);
            if (await store.HasInstallationAsync(id, at, cancellationToken))
                throw new AccessCommandException("invalidState", "A current or scheduled installation still uses the meter.");
            meter.Retire(false, new(actorId, at, version, reason));
            await unitOfWork.CommitAsync(cancellationToken);
            return await FindAsync(id, permissions!, at, cancellationToken);
        }, cancellationToken);
    }

    public Task<DirectoryPage<VerificationView>> ListVerificationsAsync(Guid id, DirectoryFilters filters, string? token,
        CancellationToken cancellationToken) => branchStore.ReadSnapshotAsync(async () =>
    {
        var at = branchAccess.ReadTime();
        var permissions = await access.AuthorizeAsync(false, cancellationToken);
        await FindAsync(id, permissions, at, cancellationToken);
        var matched = (filters.BranchId is null && filters.RegionId is null)
            || await store.MatchesRecipientAsync(id, permissions, filters, at, cancellationToken);
        return await PageAsync("meterVerifications", id, filters, token, permissions, at,
            () => verifications.HighWaterAsync(id, cancellationToken),
            async (water, after) => matched ? await verifications.ListAsync(id, permissions, filters, water, after, at, cancellationToken) : [],
            item => new(item.CreatedAt, item.Id));
    }, cancellationToken);

    public Task<VerificationView> CreateVerificationAsync(Guid id, long version, VerificationInput input, AccessCommandKey key,
        CancellationToken cancellationToken)
    {
        var actorId = branchAccess.ActorId();
        var at = branchAccess.ReadTime();
        BranchSecurity? permissions = null;
        return verifications.ExecuteAsync(actorId, id, key, at, async () =>
        {
            permissions = await access.AuthorizeAsync(true, cancellationToken);
            await FindAsync(id, permissions, at, cancellationToken);
        }, async () =>
        {
            var meter = await LoadAsync(id, version, cancellationToken);
            if (!await store.AttachmentsAvailableAsync([input.CertificateFileId], id, permissions!, at, cancellationToken))
                throw new AccessCommandException("resourceNotFound", "The ready verification certificate is unavailable.");
            try
            {
                meter.Verify(input.VerifiedOn, input.ValidUntil, input.CertificateFileId, input.Result, new(actorId, at, version, input.Reason));
            }
            catch (DomainException e) { throw new AccessCommandException("invalidMeteringData", e.Message); }
            var verification = verifications.Stage(id, input, at);
            await unitOfWork.CommitAsync(cancellationToken);
            return verification;
        }, cancellationToken);
    }

    private async Task<DirectoryPage<T>> PageAsync<T>(string directory, Guid? parent, DirectoryFilters filters, string? token,
        BranchSecurity permissions, DateTimeOffset at, Func<Task<long>> highWater, Func<long, DirectoryPosition?, Task<IReadOnlyList<T>>> list,
        Func<T, DirectoryPosition> position)
    {
        var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            directory, parent, actor = branchAccess.ActorId(), filters, permissions.Version
        })));
        var current = token is null ? null : cursor.Read(token, binding, at);
        var water = current?.HighWater ?? await highWater();
        var items = await list(water, current?.After);
        var next = items.Count > filters.Limit
            ? cursor.Write(water, position(items[filters.Limit - 1]), current?.ExpiresAt ?? at.AddDays(1), binding)
            : null;
        return new(items.Take(filters.Limit).ToArray(), next);
    }

    private async Task<Meter> LoadAsync(Guid id, long version, CancellationToken cancellationToken)
    {
        var meter = await meters.FindAsync(id, cancellationToken) ?? throw NotFound();
        if (meter.Version != version) throw new AccessCommandException("versionConflict", "Meter version changed.", meter.Version);
        if (meter.Archived) throw new AccessCommandException("invalidState", "The meter is archived.");
        return meter;
    }

    private async Task<MeterView> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken) =>
        await store.FindAsync(id, permissions, at, cancellationToken) ?? throw NotFound();

    private static AccessCommandException NotFound() => new("resourceNotFound", "Meter was not found.");
}
