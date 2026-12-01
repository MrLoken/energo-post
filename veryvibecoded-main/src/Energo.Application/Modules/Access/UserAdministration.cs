using Energo.Application.Abstractions;

namespace Energo.Application.Modules.Access;

public sealed record ManagedUser(Guid Id, long Version, string DisplayName, string Email, bool IsService, bool IsActive);
public sealed record AccessCommandKey(Guid IdempotencyKey, string Fingerprint);
public sealed class AccessCommandException(string code, string message, long? currentVersion = null) : Exception(message)
{
    public string Code { get; } = code;
    public long? CurrentVersion { get; } = currentVersion;
}

public interface IUserAdministrationStore
{
    Task<bool> IsNetworkAdministratorAsync(Guid userId, CancellationToken cancellationToken);
    Task<ManagedUser?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<ManagedUser> CreateAsync(string email, string displayName, bool service, string password, CancellationToken cancellationToken);
    Task<ManagedUser> UpdateAsync(ManagedUser user, string? password, CancellationToken cancellationToken);
    Task<bool> IsLastNetworkAdministratorAsync(Guid userId, CancellationToken cancellationToken);
    Task<ManagedUser> ExecuteAsync(Guid actorId, string operation, Guid? target, AccessCommandKey key,
        DateTimeOffset now, string reason, Func<Task<ManagedUser>> command, CancellationToken cancellationToken);
}

public sealed class UserAdministration(IUserAdministrationStore store, ICurrentActor actor, IClock clock)
{
    public async Task<ManagedUser> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        await RequireAdministratorAsync(ActorId(), cancellationToken);
        return await FindAsync(id, cancellationToken);
    }

    public Task<ManagedUser> CreateAsync(AccessCommandKey key, string email, string displayName, bool service, string password,
        CancellationToken cancellationToken) =>
        ExecuteAsync("createUser", null, key, "User created", () =>
            store.CreateAsync(email, displayName, service, password, cancellationToken), cancellationToken);

    public Task<ManagedUser> UpdateAsync(Guid id, long expected, AccessCommandKey key, string email, string displayName,
        CancellationToken cancellationToken) =>
        ExecuteAsync("updateUser", id, key, "User profile updated", async () =>
        {
            var user = await FindForUpdateAsync(id, expected, cancellationToken);
            return await store.UpdateAsync(user with { Email = email, DisplayName = displayName }, null, cancellationToken);
        }, cancellationToken);

    public Task<ManagedUser> ArchiveAsync(Guid id, long expected, AccessCommandKey key, string reason,
        CancellationToken cancellationToken) =>
        ExecuteAsync("archiveUser", id, key, reason, async () =>
        {
            var user = await FindForUpdateAsync(id, expected, cancellationToken);
            if (await store.IsLastNetworkAdministratorAsync(id, cancellationToken))
                throw new AccessCommandException("lastAdministrator", "The last active network administrator cannot be archived.");
            return await store.UpdateAsync(user with { IsActive = false }, null, cancellationToken);
        }, cancellationToken);

    public Task<ManagedUser> ResetPasswordAsync(Guid id, long expected, AccessCommandKey key, string password,
        CancellationToken cancellationToken) =>
        ExecuteAsync("resetPassword", id, key, "Password reset", async () =>
        {
            var user = await FindForUpdateAsync(id, expected, cancellationToken);
            if (user.IsService) throw new AccessCommandException("incompatibleUserKind", "A service user cannot use password authentication.");
            return await store.UpdateAsync(user, password, cancellationToken);
        }, cancellationToken);

    private Task<ManagedUser> ExecuteAsync(string operation, Guid? target, AccessCommandKey key, string reason,
        Func<Task<ManagedUser>> command, CancellationToken cancellationToken) =>
        store.ExecuteAsync(ActorId(), operation, target, key, clock.UtcNow, reason, command, cancellationToken);

    private Guid ActorId() => actor.IsAuthenticated && actor.UserId is { } id
        ? id : throw new AccessCommandException("unauthenticated", "Authentication required.");

    private async Task RequireAdministratorAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!await store.IsNetworkAdministratorAsync(id, cancellationToken))
            throw new AccessCommandException("permissionDenied", "Network administrator access is required.");
    }

    private async Task<ManagedUser> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await store.FindAsync(id, cancellationToken)
        ?? throw new AccessCommandException("resourceNotFound", "User not found.");

    private async Task<ManagedUser> FindForUpdateAsync(Guid id, long expected, CancellationToken cancellationToken)
    {
        var user = await FindAsync(id, cancellationToken);
        if (user.Version != expected)
            throw new AccessCommandException("versionConflict", "User version changed.", user.Version);
        if (!user.IsActive)
            throw new AccessCommandException("invalidState", "The user is archived.");
        return user;
    }
}
