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
namespace Energo.Domain.Modules.Registry;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record FloorPlanSnapshot(Guid Id, long Version, bool Archived,
    Guid BranchId,
    Guid FileId,
    IReadOnlyList<EquipmentMarker> Markers);

public sealed partial class FloorPlan
{
    public FloorPlanSnapshot CaptureState() => new(Id, Version, Archived,
        BranchId,
        FileId,
        Rules.Snapshot(Markers));
    public static FloorPlan Restore(FloorPlanSnapshot state) => new(state);
    private FloorPlan(FloorPlanSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        BranchId = state.BranchId;
        FileId = state.FileId;
        Markers = Rules.Snapshot(state.Markers);
    }
}
