using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Analytics;
using Energo.Domain.Modules.Automation;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Exchange;
using Energo.Domain.Modules.Maintenance;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;
namespace Energo.Domain.Modules.Access;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record RoleAssignmentSnapshot(Guid Id, long Version, bool Archived,
    Guid UserId,
    Role Role,
    AccessScope Scope);

public sealed partial class RoleAssignment
{
    public RoleAssignmentSnapshot CaptureState() => new(Id, Version, Archived,
        UserId,
        Role,
        Scope);
    public static RoleAssignment Restore(RoleAssignmentSnapshot state) => new(state);
    private RoleAssignment(RoleAssignmentSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        UserId = state.UserId;
        Role = state.Role;
        Scope = state.Scope;
    }
}
