using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;

namespace Energo.Application.Modules.Access;

public enum DirectorySort { Created, Newest, Id }
public sealed record DirectoryFilters(int Limit, DirectorySort Sort, Guid? BranchId, Guid? RegionId, string? Search, bool IncludeArchived);
public sealed record DirectoryPosition(DateTimeOffset CreatedAt, Guid Id);
public sealed record DirectoryEntry<T>(T Item, DirectoryPosition Position);
public sealed record DirectoryPage<T>(IReadOnlyList<T> Items, string? NextCursor);
public sealed record DirectoryScope(bool Network, Guid[] Regions, Guid[] Branches, string Version);

public interface IAccessDirectoryReader
{
    Task<T> ReadSnapshotAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken);
    Task<DirectoryScope?> FindScopeAsync(Guid actorId, DateTimeOffset now, CancellationToken cancellationToken);
    Task<long> ReadHighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<DirectoryEntry<ManagedUser>>> ListUsersAsync(DirectoryFilters filters, long highWater,
        DirectoryPosition? after, DateTimeOffset now, CancellationToken cancellationToken);
    Task<IReadOnlyList<DirectoryEntry<ManagedRoleAssignment>>> ListRolesAsync(DirectoryFilters filters, DirectoryScope scope,
        long highWater, DirectoryPosition? after, DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed class AccessDirectory(IAccessDirectoryReader reader, ICurrentActor actor, IClock clock, DirectoryCursor cursors)
{
    public Task<DirectoryPage<ManagedUser>> ListUsersAsync(DirectoryFilters filters, string? cursor, CancellationToken cancellationToken) =>
        ReadAsync("users", filters, cursor, true,
            (_, highWater, after, now) => reader.ListUsersAsync(filters, highWater, after, now, cancellationToken), cancellationToken);

    public Task<DirectoryPage<ManagedRoleAssignment>> ListRolesAsync(DirectoryFilters filters, string? cursor, CancellationToken cancellationToken) =>
        ReadAsync("roles", filters, cursor, false,
            (scope, highWater, after, now) => reader.ListRolesAsync(filters, scope, highWater, after, now, cancellationToken), cancellationToken);

    private Task<DirectoryPage<T>> ReadAsync<T>(string directory, DirectoryFilters filters, string? token, bool needsNetwork,
        Func<DirectoryScope, long, DirectoryPosition?, DateTimeOffset, Task<IReadOnlyList<DirectoryEntry<T>>>> read,
        CancellationToken cancellationToken) =>
        reader.ReadSnapshotAsync(async () =>
        {
            if (!actor.IsAuthenticated || actor.UserId is not { } id)
                throw new AccessCommandException("unauthenticated", "Authentication required.");
            var now = clock.UtcNow;
            var scope = await reader.FindScopeAsync(id, now, cancellationToken);
            if (scope is null || needsNetwork && !scope.Network)
                throw new AccessCommandException("permissionDenied", "Administrator access is required.");

            var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { directory, id, filters, scope.Version })));
            var cursor = token is null ? null : cursors.Read(token, binding, now);
            var highWater = cursor?.HighWater ?? await reader.ReadHighWaterAsync(cancellationToken);
            var entries = await read(scope, highWater, cursor?.After, now);
            var items = entries.Take(filters.Limit).Select(x => x.Item).ToArray();
            var next = entries.Count > filters.Limit
                ? cursors.Write(highWater, entries[filters.Limit - 1].Position, cursor?.ExpiresAt ?? now.AddDays(1), binding)
                : null;
            return new DirectoryPage<T>(items, next);
        }, cancellationToken);
}
