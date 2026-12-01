using Energo.Application.Abstractions;
using Energo.Domain.Modules.Access;

namespace Energo.Application.Modules.Access;

public interface ICurrentAccessReader
{
    Task<SessionUser?> FindUserAsync(Guid userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RoleAssignment>> ListAssignmentsAsync(Guid userId, CancellationToken cancellationToken);
}

public sealed record CurrentAccessProfile(SessionUser User, IReadOnlyList<PermissionGrant> Grants);

public sealed class CurrentAccess(ICurrentActor actor, ICurrentAccessReader reader)
{
    private static readonly string[] CommonPermissions =
    [
        "registry.read", "customization.read", "customization.write", "metering.read", "metering.write",
        "calculation.read", "maintenance.read", "maintenance.write", "analytics.read", "automation.read",
        "automation.write", "exchange.read", "exchange.write", "optional.read", "optional.write"
    ];

    private static readonly string[] SupervisoryPermissions =
    [
        "registry.write", "metering.approve", "maintenance.accept", "analytics.write", "audit.read"
    ];

    public async Task<CurrentAccessProfile?> GetAsync(CancellationToken cancellationToken)
    {
        if (!actor.IsAuthenticated || actor.UserId is not { } userId) return null;
        var user = await reader.FindUserAsync(userId, cancellationToken);
        if (user is null) return null;

        var assignments = await reader.ListAssignmentsAsync(userId, cancellationToken);
        var grants = assignments.Where(x => !x.Archived).SelectMany(x =>
                Permissions(x.Role).Select(permission => new PermissionGrant(permission, x.Scope)))
            .DistinctBy(grant => (grant.Permission, grant.Scope.Kind, grant.Scope.RegionId,
                string.Join(",", grant.Scope.BranchIds.Order())))
            .ToArray();

        return new(user, grants);
    }

    internal static IEnumerable<string> Permissions(Role role) => role switch
    {
        Role.Employee => CommonPermissions,
        Role.Manager => [.. CommonPermissions, .. SupervisoryPermissions],
        Role.Operations or Role.RegionalManager => [.. CommonPermissions, .. SupervisoryPermissions, "calculation.write"],
        Role.Administrator => [.. CommonPermissions, .. SupervisoryPermissions, "calculation.write", "access.read", "access.write"],
        _ => []
    };
}
