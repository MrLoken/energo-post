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
namespace Energo.Domain.Modules.Maintenance;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record MaintenancePlanSnapshot(Guid Id, long Version, bool Archived,
    Guid BranchId,
    Timeline<Recurrence> Schedule, Guid? EquipmentId = null);

public sealed partial class MaintenancePlan
{
    public MaintenancePlanSnapshot CaptureState() => new(Id, Version, Archived,
        BranchId,
        Schedule, EquipmentId);
    public static MaintenancePlan Restore(MaintenancePlanSnapshot state) => new(state);
    private MaintenancePlan(MaintenancePlanSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        BranchId = state.BranchId;
        EquipmentId = state.EquipmentId;
        Schedule = state.Schedule;
    }
}
