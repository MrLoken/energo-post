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
namespace Energo.Domain.Modules.Calculation;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record CalculationSnapshotSnapshot(Guid Id, long Version, bool Archived,
    CalculationProvenance Provenance,
    IReadOnlyList<ConsumptionSlice> Consumption,
    IReadOnlyList<MoneyBreakdown> Costs,
    bool Published);

public sealed partial class CalculationSnapshot
{
    public CalculationSnapshotSnapshot CaptureState() => new(Id, Version, Archived,
        Provenance,
        Rules.Snapshot(Consumption),
        Rules.Snapshot(Costs),
        Published);
    public static CalculationSnapshot Restore(CalculationSnapshotSnapshot state) => new(state);
    private CalculationSnapshot(CalculationSnapshotSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        Provenance = state.Provenance;
        Consumption = Rules.Snapshot(state.Consumption);
        Costs = Rules.Snapshot(state.Costs);
        Published = state.Published;
    }
}
