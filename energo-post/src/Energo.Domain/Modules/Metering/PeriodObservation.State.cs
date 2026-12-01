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
namespace Energo.Domain.Modules.Metering;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record PeriodObservationSnapshot(Guid Id, long Version, bool Archived,
    Guid OwnerId,
    Guid UnitId,
    PeriodObservationKind Kind,
    IReadOnlyList<PeriodObservationRevision> Revisions);

public sealed partial class PeriodObservation
{
    public PeriodObservationSnapshot CaptureState() => new(Id, Version, Archived,
        OwnerId,
        UnitId,
        Kind,
        Rules.Snapshot(_revisions));
    public static PeriodObservation Restore(PeriodObservationSnapshot state) => new(state);
    private PeriodObservation(PeriodObservationSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        OwnerId = state.OwnerId;
        UnitId = state.UnitId;
        Kind = state.Kind;
        _revisions.AddRange(state.Revisions);
    }
}
