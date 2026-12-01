using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Calculation;
using Energo.Application.Modules.Customization;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Registry;

namespace Energo.Application.Modules.Registry;

public sealed record BranchExternalId(string Source, string Value);
public sealed record BranchEditable(string Name, Address Address, Guid TypeId, int Floors, Guid[] ResponsibleUserIds,
    Guid[] PhotoFileIds, Guid[] DocumentFileIds, IReadOnlyDictionary<Guid, FieldValue> Fields);
public sealed record BranchView(Guid Id, long Version, string Code, string Name, Address Address, Guid TypeId, int Floors,
    Guid RegionId, decimal Area, string Timezone, OpeningInterval[] Weekly, ScheduleException[] Exceptions,
    Guid[] ResponsibleUserIds, DateOnly OperationFrom, DateOnly? OperationTo, Guid[] PhotoFileIds, Guid[] DocumentFileIds,
    IReadOnlyDictionary<Guid, CatalogEntryField> Fields, BranchExternalId[] ExternalIds, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt, bool Archived);
public sealed record BranchSecurity(AccessScope[] Scopes, string Version)
{
    public bool Covers(ObjectLocation location) => Scopes.Any(x => x.Covers(location));
}

public interface IBranchStore
{
    Task<T> ReadSnapshotAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken);
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<BranchView>> ListAsync(BranchSecurity permissions, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken);
    Task<BranchView?> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken);
    Task<bool> IsValidTypeAsync(Guid typeId, CancellationToken cancellationToken);
    Task<bool> IsActiveRegionAsync(Guid regionId, CancellationToken cancellationToken);
    Task<bool> UsersAvailableAsync(Guid[] ids, ObjectLocation target, BranchSecurity permissions, CancellationToken cancellationToken);
    Task<bool> AttachmentsAvailableAsync(Guid[] files, Guid branchId, CancellationToken cancellationToken);
    Task<EntitySchema?> PublishedSchemaAsync(CancellationToken cancellationToken);
    Task<bool> FieldsReferencesAvailableAsync(IReadOnlyDictionary<Guid, FieldValue> fields, BranchSecurity permissions, CancellationToken cancellationToken);
    Task<bool> HasUnfinishedWorkAsync(Guid id, CancellationToken cancellationToken);
    void StageExternalIds(Guid id, BranchExternalId[] externalIds);
    Task<BranchView> ExecuteAsync(Guid actorId, string operation, Guid? id, AccessCommandKey key, DateTimeOffset at,
        Func<Task> authorize, Func<Task<BranchView>> command, CancellationToken cancellationToken);
}

public sealed class BranchDirectory(IBranchStore store, IAggregateRepository<Branch> repository, IAggregateRepository<EntitySchema> schemas,
    IUnitOfWork unitOfWork, IBranchHistoryStore history, ICurrentActor actor, ICurrentAccessReader access, IntegrationTokens integrations, IClock clock,
    DirectoryCursor cursor, CalculationInvalidations invalidations)
{
    public Task<DirectoryPage<BranchView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken cancellationToken) =>
        store.ReadSnapshotAsync(async () =>
        {
            var permissions = await AuthorizeAsync(false, cancellationToken);
            var now = ReadTime();
            var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                directory = "branches", actor = ActorId(), filters, permissions.Version
            })));
            var current = token is null ? null : cursor.Read(token, binding, now);
            var water = current?.HighWater ?? await store.HighWaterAsync(cancellationToken);
            var items = await store.ListAsync(permissions, filters, water, current?.After, now, cancellationToken);
            var next = items.Count > filters.Limit
                ? cursor.Write(water, new(items[filters.Limit - 1].CreatedAt, items[filters.Limit - 1].Id),
                    current?.ExpiresAt ?? now.AddDays(1), binding)
                : null;
            return new DirectoryPage<BranchView>(items.Take(filters.Limit).ToArray(), next);
        }, cancellationToken);

    public Task<BranchView> GetAsync(Guid id, CancellationToken cancellationToken) => store.ReadSnapshotAsync(async () =>
    {
        var permissions = await AuthorizeAsync(false, cancellationToken);
        return await FindAsync(id, permissions, ReadTime(), cancellationToken);
    }, cancellationToken);

    public Task<BranchView> CreateAsync(string code, BranchEditable entry, BranchParameters parameters, DateOnly from, DateOnly? to,
        BranchExternalId[] externalIds, AccessCommandKey key, CancellationToken cancellationToken) =>
        ExecuteAsync("createBranch", null, parameters.RegionId, key, async (actorId, at, permissions, _) =>
        {
            if (!await store.IsActiveRegionAsync(parameters.RegionId, cancellationToken)) throw NotFound();
            var id = Guid.NewGuid();
            await ValidateLinksAsync(entry, new(id, parameters.RegionId), permissions, cancellationToken);
            var schema = await store.PublishedSchemaAsync(cancellationToken);
            var values = await ExtensionValuesAsync(schema, entry.Fields, null, permissions, cancellationToken);
            var period = OperatingPeriod(from, to, parameters.TimeZoneId);
            var branch = new Branch(id, code, entry.Name, entry.Address, entry.TypeId, entry.Floors, period,
                parameters, entry.ResponsibleUserIds, from, to, schema?.Id, values, entry.PhotoFileIds, entry.DocumentFileIds);
            repository.Add(branch, new(actorId, at, 1, "Branch created"));
            history.StageInitial(id, period, parameters, at);
            store.StageExternalIds(id, externalIds);
            return await CommitAsync(id, permissions, at, cancellationToken);
        }, cancellationToken);

    public Task<BranchView> UpdateAsync(Guid id, long expected, BranchEditable entry, AccessCommandKey key,
        CancellationToken cancellationToken) =>
        ExecuteAsync("updateBranch", id, null, key, async (actorId, at, permissions, current) =>
        {
            var branch = await LoadAsync(id, expected, cancellationToken);
            await ValidateLinksAsync(entry, new(id, current!.RegionId), permissions, cancellationToken);
            var schema = branch.SchemaId is { } schemaId ? await schemas.FindAsync(schemaId, cancellationToken) : null;
            var latest = await store.PublishedSchemaAsync(cancellationToken);
            if (latest is not null && latest.Id != schema?.Id)
            {
                // Published branch extensions are additive and optional; prior values stay valid.
                branch.AdoptExtensionSchema(latest, new(actorId, at, branch.Version, "Adopt optional branch extension"));
                schema = latest;
            }
            var fields = await ExtensionValuesAsync(schema, entry.Fields, branch.Fields, permissions, cancellationToken);
            branch.Update(entry.Name, entry.Address, entry.TypeId, entry.ResponsibleUserIds, entry.PhotoFileIds,
                entry.DocumentFileIds, new(actorId, at, branch.Version, "Branch updated"), entry.Floors, fields);
            return await CommitAsync(id, permissions, at, cancellationToken);
        }, cancellationToken);

    public Task<BranchView> ArchiveAsync(Guid id, long expected, string reason, AccessCommandKey key,
        CancellationToken cancellationToken) =>
        ExecuteAsync("archiveBranch", id, null, key, async (actorId, at, permissions, _) =>
        {
            var branch = await LoadAsync(id, expected, cancellationToken);
            if (await store.HasUnfinishedWorkAsync(id, cancellationToken))
                throw new AccessCommandException("invalidState", "The branch still has unfinished work.");
            branch.Close(new(actorId, at, expected, reason), false);
            return await CommitAsync(id, permissions, at, cancellationToken);
        }, cancellationToken);

    public Task<DirectoryPage<BranchHistoryView>> ListHistoryAsync(Guid id, DirectoryFilters filters, string? token,
        CancellationToken cancellationToken) =>
        store.ReadSnapshotAsync(async () =>
        {
            var at = ReadTime();
            var permissions = await AuthorizeAsync(false, cancellationToken);
            var branch = await FindAsync(id, permissions, at, cancellationToken);
            var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                directory = "branchHistory", branch = id, actor = ActorId(), filters, permissions.Version, branch.RegionId
            })));
            var current = token is null ? null : cursor.Read(token, binding, at);
            if (filters.BranchId is { } requested && requested != id) return new DirectoryPage<BranchHistoryView>([], null);
            var water = current?.HighWater ?? await history.HighWaterAsync(id, cancellationToken);
            var items = await history.ListAsync(id, filters, water, current?.After, cancellationToken);
            var next = items.Count > filters.Limit
                ? cursor.Write(water, new(items[filters.Limit - 1].CreatedAt, items[filters.Limit - 1].Id),
                    current?.ExpiresAt ?? at.AddDays(1), binding)
                : null;
            return new DirectoryPage<BranchHistoryView>(items.Take(filters.Limit).ToArray(), next);
        }, cancellationToken);

    public Task<BranchHistoryView> AddHistoryAsync(Guid id, long version, EffectivePeriod period, BranchParameters parameters,
        string reason, AccessCommandKey key, CancellationToken cancellationToken)
    {
        var actorId = ActorId();
        var at = ReadTime();
        return history.ExecuteAsync(actorId, id, key, at, async () =>
        {
            var permissions = await AuthorizeAsync(true, cancellationToken);
            var current = await FindAsync(id, permissions, at, cancellationToken);
            if (parameters.RegionId != current.RegionId && !permissions.Scopes.Any(
                scope => scope.Kind == ScopeKind.Network || scope.Kind == ScopeKind.Region && scope.RegionId == parameters.RegionId))
                throw NotFound();
        }, async () =>
        {
            var branch = await LoadAsync(id, version, cancellationToken);
            if (!await store.IsActiveRegionAsync(parameters.RegionId, cancellationToken)) throw NotFound();
            var areaChanged = branch.Parameters.Entries.Any(x => x.Value.Area != parameters.Area && x.Period.Overlaps(period));
            try { branch.ChangeParameters(period, parameters, new(actorId, at, version, reason)); }
            catch (DomainException e) { throw new AccessCommandException("invalidBranchData", e.Message); }
            var result = await history.ReplaceAsync(id, period, parameters, reason.Trim(), at, cancellationToken);
            if (areaChanged)
                await invalidations.StageAreaAsync(branch.Id, null, period, at, cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);
            return result;
        }, cancellationToken);
    }

    private Task<BranchView> ExecuteAsync(string operation, Guid? id, Guid? region, AccessCommandKey key,
        Func<Guid, DateTimeOffset, BranchSecurity, BranchView?, Task<BranchView>> command, CancellationToken cancellationToken)
    {
        var actorId = ActorId();
        var at = ReadTime();
        BranchSecurity? permissions = null;
        BranchView? current = null;
        return store.ExecuteAsync(actorId, operation, id, key, at, async () =>
        {
            permissions = await AuthorizeAsync(true, cancellationToken);
            if (id is { } target) current = await FindAsync(target, permissions, at, cancellationToken);
            else if (!permissions.Scopes.Any(x => x.Kind == ScopeKind.Network || x.Kind == ScopeKind.Region && x.RegionId == region))
                throw NotFound();
        }, () => command(actorId, at, permissions!, current), cancellationToken);
    }

    internal async Task<BranchSecurity> AuthorizeAsync(bool write, CancellationToken cancellationToken, bool allowOperations = false, bool allowEmployeeBranch = false)
    {
        var id = ActorId();
        if (actor.IntegrationTokenId is { } tokenId)
        {
            var token = await integrations.AuthorizeAsync(tokenId, id, write ? "registry.write" : "registry.read",
                role => !write || CanWrite(role) || allowOperations && role == Role.Operations, cancellationToken);
            if (token is null) throw new AccessCommandException("permissionDenied", "Token does not grant branch access.");
            return new([token.Scope], token.Id.ToString("D"));
        }
        if (await access.FindUserAsync(id, cancellationToken) is null)
            throw new AccessCommandException("unauthenticated", "Authentication required.");
        var roles = (await access.ListAssignmentsAsync(id, cancellationToken))
            .Where(x => !x.Archived && (!write || CanWrite(x.Role) || allowOperations && x.Role == Role.Operations
                || allowEmployeeBranch && x.Role == Role.Employee && x.Scope.Kind == ScopeKind.Branches)).OrderBy(x => x.Id).ToArray();
        if (roles.Length == 0) throw new AccessCommandException("permissionDenied", "Registry access is required.");
        return new(roles.Select(x => x.Scope).ToArray(), JsonSerializer.Serialize(roles.Select(x => new { x.Id, x.Version })));
    }

    private static bool CanWrite(Role role) => role is Role.Manager or Role.RegionalManager or Role.Administrator;

    private async Task ValidateLinksAsync(BranchEditable entry, ObjectLocation target, BranchSecurity permissions,
        CancellationToken cancellationToken)
    {
        if (!await store.IsValidTypeAsync(entry.TypeId, cancellationToken)
            || !await store.UsersAvailableAsync(entry.ResponsibleUserIds, target, permissions, cancellationToken)
            || !await store.AttachmentsAvailableAsync(entry.PhotoFileIds.Concat(entry.DocumentFileIds).Distinct().ToArray(),
                target.BranchId, cancellationToken))
            throw new AccessCommandException("resourceNotFound", "A branch reference is unavailable.");
    }

    internal async Task<IReadOnlyDictionary<Guid, FieldValue>> ExtensionValuesAsync(EntitySchema? schema,
        IReadOnlyDictionary<Guid, FieldValue> input, IReadOnlyDictionary<Guid, FieldValue>? prior,
        BranchSecurity permissions, CancellationToken cancellationToken)
    {
        if (schema is null)
        {
            if (input.Count > 0) throw new AccessCommandException("invalidFieldValue", "No extension fields are declared for this record.");
            return input;
        }
        if (input.Keys.Any(id => !schema.Fields.TryGetValue(id, out var field) || !field.Editable || field.Computed))
            throw new AccessCommandException("invalidFieldValue", "An extension field is not editable.");
        var values = input.ToDictionary();
        if (prior is not null)
            foreach (var (id, value) in prior)
                if (!schema.Fields[id].Editable || schema.Fields[id].Computed)
                    values.Add(id, value);
        IReadOnlyDictionary<Guid, FieldValue> validated;
        try { validated = schema.Validate(values, prior is null); }
        catch (DomainException e) { throw new AccessCommandException("invalidFieldValue", e.Message); }
        if (!await store.FieldsReferencesAvailableAsync(validated, permissions, cancellationToken))
            throw new AccessCommandException("invalidFieldValue", "An extension reference is unavailable.");
        return validated;
    }

    private static EffectivePeriod OperatingPeriod(DateOnly from, DateOnly? to, string timezone)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timezone);
        DateTimeOffset ConvertDate(DateOnly date)
        {
            var time = date.ToDateTime(TimeOnly.MinValue);
            if (zone.IsInvalidTime(time)) throw new AccessCommandException("invalidBranchData", "The operation boundary is invalid in this timezone.");
            return new DateTimeOffset(time, zone.GetUtcOffset(time)).ToUniversalTime();
        }
        var start = ConvertDate(from);
        DateTimeOffset? end = to is { } date ? ConvertDate(date) : null;
        if (end <= start) throw new AccessCommandException("invalidBranchData", "The operation period must be nonempty.");
        return new(start, end);
    }

    private async Task<Branch> LoadAsync(Guid id, long expected, CancellationToken cancellationToken)
    {
        var branch = await repository.FindAsync(id, cancellationToken) ?? throw NotFound();
        if (branch.Version != expected) throw new AccessCommandException("versionConflict", "Branch version changed.", branch.Version);
        if (branch.Archived) throw new AccessCommandException("invalidState", "The branch is archived.");
        return branch;
    }

    private async Task<BranchView> CommitAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken)
    {
        await unitOfWork.CommitAsync(cancellationToken);
        return await FindAsync(id, permissions, at, cancellationToken);
    }

    private async Task<BranchView> FindAsync(Guid id, BranchSecurity permissions, DateTimeOffset at, CancellationToken cancellationToken) =>
        await store.FindAsync(id, permissions, at, cancellationToken) ?? throw NotFound();

    internal Guid ActorId() => actor.IsAuthenticated && actor.UserId is { } id
        ? id : throw new AccessCommandException("unauthenticated", "Authentication required.");

    internal DateTimeOffset ReadTime()
    {
        var now = clock.UtcNow;
        return now.AddTicks(-(now.Ticks % 10));
    }

    private static AccessCommandException NotFound() => new("resourceNotFound", "Branch or referenced region not found.");
}
