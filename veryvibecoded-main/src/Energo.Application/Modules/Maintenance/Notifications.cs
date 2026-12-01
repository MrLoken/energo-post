using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Registry;
using Energo.Domain.Modules.Maintenance;

namespace Energo.Application.Modules.Maintenance;

public sealed record NotificationView(Guid Id, long Version, string Title, string Body, string TargetType, Guid TargetId, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);
public interface INotificationStore
{
    Task<long> HighWaterAsync(CancellationToken ct);
    Task<NotificationView?> FindAsync(Guid id, Guid recipient, BranchSecurity grants, DateTimeOffset at, CancellationToken ct);
    Task<IReadOnlyList<NotificationView>> ListAsync(Guid recipient, BranchSecurity grants, DirectoryFilters filters, long water, DirectoryPosition? after, DateTimeOffset at, CancellationToken ct);
    Task<NotificationView> ExecuteAsync(Guid actor, Guid id, AccessCommandKey key, DateTimeOffset at, Func<Task> authorize, Func<Task<NotificationView>> command, CancellationToken ct);
}

public sealed class Notifications(INotificationStore store, IBranchStore snapshots, BranchDirectory context, ScopedRoleAccess access,
    IAggregateRepository<Notification> repository, IUnitOfWork unitOfWork, DirectoryCursor cursor)
{
    public Task<DirectoryPage<NotificationView>> ListAsync(DirectoryFilters filters, string? token, CancellationToken ct) => snapshots.ReadSnapshotAsync(async () =>
    {
        var actor = context.ActorId(); var at = context.ReadTime(); var grants = await access.AuthorizeAsync("maintenance.read", _ => true, ct);
        var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { directory = "notifications", actor, filters, grants.Version })));
        var current = token is null ? null : cursor.Read(token, binding, at);
        var water = current?.HighWater ?? await store.HighWaterAsync(ct);
        var rows = await store.ListAsync(actor, grants, filters, water, current?.After, at, ct);
        var next = rows.Count > filters.Limit ? cursor.Write(water, new(rows[filters.Limit - 1].CreatedAt, rows[filters.Limit - 1].Id), current?.ExpiresAt ?? at.AddDays(1), binding) : null;
        return new DirectoryPage<NotificationView>(rows.Take(filters.Limit).ToArray(), next);
    }, ct);

    public Task<NotificationView> MarkReadAsync(Guid id, long expected, AccessCommandKey key, CancellationToken ct)
    {
        var actor = context.ActorId(); var at = context.ReadTime(); BranchSecurity? grants = null;
        return store.ExecuteAsync(actor, id, key, at, async () =>
        {
            grants = await access.AuthorizeAsync("maintenance.write", _ => true, ct);
            _ = await store.FindAsync(id, actor, grants, at, ct) ?? throw Missing();
        }, async () =>
        {
            var notification = await repository.FindAsync(id, ct) ?? throw Missing();
            if (notification.Version != expected) throw new AccessCommandException("versionConflict", "Notification version changed.", notification.Version);
            if (notification.Archived) throw new AccessCommandException("invalidState", "Notification is archived.");
            notification.MarkRead(new(actor, at, expected, "Notification read"));
            await unitOfWork.CommitAsync(ct);
            return await store.FindAsync(id, actor, grants!, at, ct) ?? throw Missing();
        }, ct);
    }
    private static AccessCommandException Missing() => new("resourceNotFound", "Notification not found.");
}
