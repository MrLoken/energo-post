using System.Collections.Frozen;
using Energo.Domain.Common;
namespace Energo.Domain.Modules.Access;

public enum ScopeKind { Network, Region, Branches }
public enum Role { Employee, Manager, Operations, RegionalManager, Administrator }
public sealed record ObjectLocation(Guid BranchId, Guid RegionId);

public sealed class AccessScope
{
    public ScopeKind Kind { get; }
    public Guid? RegionId { get; }
    public IReadOnlySet<Guid> BranchIds { get; }
    private AccessScope(ScopeKind kind, Guid? region, IEnumerable<Guid> branches)
    { Kind = kind; RegionId = region; BranchIds = branches.ToFrozenSet(); }
    public static AccessScope Network() => new(ScopeKind.Network, null, []);
    public static AccessScope Region(Guid id) => new(ScopeKind.Region, Rules.Id(id), []);
    public static AccessScope Branches(IEnumerable<Guid> ids)
    {
        var values = Rules.Ids(ids); Rules.Require(values.Count > 0, "emptyScope", "Branch scope cannot be empty.");
        return new(ScopeKind.Branches, null, values);
    }
    public bool Covers(ObjectLocation location) => Kind == ScopeKind.Network || Kind == ScopeKind.Region && RegionId == location.RegionId || Kind == ScopeKind.Branches && BranchIds.Contains(location.BranchId);
}

public sealed record PermissionGrant
{
    public string Permission { get; }
    public AccessScope Scope { get; }
    public PermissionGrant(string permission, AccessScope scope) { Permission = Rules.Text(permission, 100); Scope = scope; }
}

/// <summary>Evaluates each permission and its own scope together; never unions rights independently from scopes.</summary>
public static class AccessPolicy
{
    public static bool Allows(IEnumerable<PermissionGrant> grants, string permission, ObjectLocation location) =>
        grants.Any(g => g.Permission == permission && g.Scope.Covers(location));
    public static bool AllowsShared(IEnumerable<PermissionGrant> grants, string permission, IEnumerable<ObjectLocation> recipients)
    {
        var locations = recipients.ToArray(); var rights = grants.ToArray();
        return locations.Length > 0 && locations.All(l => Allows(rights, permission, l));
    }
    public static void RequireDifferentActor(Guid submittedBy, Guid approvingActor) =>
        Rules.Require(Rules.Id(submittedBy) != Rules.Id(approvingActor), "differentActorRequired", "Author cannot approve their own submission.");
}

public sealed partial class RoleAssignment : AggregateRoot
{
    public Guid UserId { get; }
    public Role Role { get; }
    public AccessScope Scope { get; }
    public RoleAssignment(Guid id, Guid userId, Role role, AccessScope scope) : base(id)
    { UserId = Rules.Id(userId); Role = Rules.EnumValue(role); Scope = scope; }
    public void Revoke(ChangeContext context, bool isLastNetworkAdministrator)
    {
        EnsureChange(context);
        Rules.Require(!(Role == Role.Administrator && Scope.Kind == ScopeKind.Network && isLastNetworkAdministrator), "lastAdministrator", "Cannot revoke last network administrator.");
        Archive(context);
    }
}
