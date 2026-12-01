using Energo.Application.Abstractions;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;

namespace Energo.Application.Modules.Access;

public sealed record ManagedRoleAssignment(Guid Id, long Version, bool Archived, Guid UserId, Role Role,
    ScopeKind ScopeKind, Guid? RegionId, Guid[] BranchIds, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public interface IRoleAdministrationStore
{
    Task<IReadOnlyList<AccessScope>> AdministratorScopesAsync(Guid userId, CancellationToken cancellationToken);
    Task<bool> IsActiveUserAsync(Guid userId, CancellationToken cancellationToken);
    Task<bool> IsActiveRegionAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<ObjectLocation>> LocateBranchesAsync(Guid[] ids, DateTimeOffset at, bool requireActive, CancellationToken cancellationToken);
    Task<(DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)> TimestampsAsync(Guid assignmentId, long version, CancellationToken cancellationToken);
    Task<bool> IsLastNetworkAdministratorAssignmentAsync(Guid assignmentId, CancellationToken cancellationToken);
    Task RevokeSessionsAsync(Guid userId, CancellationToken cancellationToken);
    Task<ManagedRoleAssignment> ExecuteAsync(Guid actorId, string operation, Guid? target, AccessCommandKey key,
        DateTimeOffset now, Func<Task> authorize, Func<Task<ManagedRoleAssignment>> command, CancellationToken cancellationToken);
}

public sealed class RoleAdministration(IRoleAdministrationStore store, IAggregateRepository<RoleAssignment> repository,
    IUnitOfWork unitOfWork, ICurrentActor actor, IClock clock)
{
    public async Task<ManagedRoleAssignment> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var scopes = await RequireAdministratorAsync(ActorId(), cancellationToken);
        var assignment = await FindAsync(id, cancellationToken);
        await AuthorizeScopeAsync(scopes, assignment.Scope, clock.UtcNow, cancellationToken);
        var (created, updated) = await store.TimestampsAsync(id, assignment.Version, cancellationToken);
        return Map(assignment, created, updated);
    }

    public Task<ManagedRoleAssignment> CreateAsync(Guid userId, Role role, AccessScope scope, AccessCommandKey key,
        CancellationToken cancellationToken)
    {
        var actorId = ActorId();
        var now = ReadTime();
        return store.ExecuteAsync(actorId, "createRoleAssignment", null, key, now, async () =>
        {
            var scopes = await RequireAdministratorAsync(actorId, cancellationToken);
            await AuthorizeScopeAsync(scopes, scope, now, cancellationToken);
        }, async () =>
        {
            await RequireActiveScopeAsync(scope, now, cancellationToken);
            if (!await store.IsActiveUserAsync(userId, cancellationToken))
                throw new AccessCommandException("resourceNotFound", "Active user not found.");
            var assignment = new RoleAssignment(Guid.NewGuid(), userId, role, scope);
            repository.Add(assignment, new(actorId, now, 1, "Role assigned"));
            await unitOfWork.CommitAsync(cancellationToken);
            return Map(assignment, now, now);
        }, cancellationToken);
    }

    public Task<ManagedRoleAssignment> ArchiveAsync(Guid id, long expected, string reason, AccessCommandKey key,
        CancellationToken cancellationToken)
    {
        var actorId = ActorId();
        var now = ReadTime();
        RoleAssignment? target = null;
        return store.ExecuteAsync(actorId, "archiveRoleAssignment", id, key, now, async () =>
        {
            var scopes = await RequireAdministratorAsync(actorId, cancellationToken);
            target = await FindAsync(id, cancellationToken);
            await AuthorizeScopeAsync(scopes, target.Scope, now, cancellationToken);
        }, async () =>
        {
            var assignment = target!;
            if (assignment.Version != expected)
                throw new AccessCommandException("versionConflict", "Role assignment version changed.", assignment.Version);
            if (assignment.Archived)
                throw new AccessCommandException("invalidState", "The role assignment is archived.");
            var last = assignment.Role == Role.Administrator && assignment.Scope.Kind == ScopeKind.Network
                && await store.IsLastNetworkAdministratorAssignmentAsync(id, cancellationToken);
            if (last)
                throw new AccessCommandException("lastAdministrator", "The last active network administrator cannot be revoked.");

            var (created, _) = await store.TimestampsAsync(id, assignment.Version, cancellationToken);
            assignment.Revoke(new(actorId, now, expected, reason), last);
            await store.RevokeSessionsAsync(assignment.UserId, cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);
            return Map(assignment, created, now);
        }, cancellationToken);
    }

    private async Task AuthorizeScopeAsync(IReadOnlyList<AccessScope> scopes, AccessScope target, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var network = scopes.Any(x => x.Kind == ScopeKind.Network);
        var visible = target.Kind switch
        {
            ScopeKind.Network => network,
            ScopeKind.Region => network || scopes.Any(x => x.Kind == ScopeKind.Region && x.RegionId == target.RegionId),
            ScopeKind.Branches => await CoversBranchesAsync(scopes, target.BranchIds, now, cancellationToken),
            _ => false
        };
        if (!visible)
            throw new AccessCommandException("resourceNotFound", "Role assignment or scope not found.");
    }

    private async Task<bool> CoversBranchesAsync(IReadOnlyList<AccessScope> scopes, IReadOnlySet<Guid> branchIds,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        var branches = await store.LocateBranchesAsync(branchIds.ToArray(), now, false, cancellationToken);
        return branches.Count == branchIds.Count && branches.All(branch => scopes.Any(scope => scope.Covers(branch)));
    }

    private async Task RequireActiveScopeAsync(AccessScope scope, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var valid = scope.Kind switch
        {
            ScopeKind.Network => true,
            ScopeKind.Region => await store.IsActiveRegionAsync(scope.RegionId!.Value, cancellationToken),
            ScopeKind.Branches => (await store.LocateBranchesAsync(scope.BranchIds.ToArray(), now, true, cancellationToken)).Count
                == scope.BranchIds.Count,
            _ => false
        };
        if (!valid) throw new AccessCommandException("resourceNotFound", "Active scope not found.");
    }

    private async Task<IReadOnlyList<AccessScope>> RequireAdministratorAsync(Guid actorId, CancellationToken cancellationToken)
    {
        var scopes = await store.AdministratorScopesAsync(actorId, cancellationToken);
        return scopes.Count > 0 ? scopes : throw new AccessCommandException("permissionDenied", "Administrator access is required.");
    }

    private async Task<RoleAssignment> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await repository.FindAsync(id, cancellationToken)
        ?? throw new AccessCommandException("resourceNotFound", "Role assignment not found.");

    private Guid ActorId() => actor.IsAuthenticated && actor.UserId is { } id
        ? id : throw new AccessCommandException("unauthenticated", "Authentication required.");

    private DateTimeOffset ReadTime()
    {
        var now = clock.UtcNow;
        return now.AddTicks(-(now.Ticks % 10));
    }

    private static ManagedRoleAssignment Map(RoleAssignment assignment, DateTimeOffset created, DateTimeOffset updated) =>
        new(assignment.Id, assignment.Version, assignment.Archived, assignment.UserId, assignment.Role,
            assignment.Scope.Kind, assignment.Scope.RegionId, assignment.Scope.BranchIds.Order().ToArray(), created, updated);
}
