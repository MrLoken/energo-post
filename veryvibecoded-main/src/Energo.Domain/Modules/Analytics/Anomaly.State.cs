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
namespace Energo.Domain.Modules.Analytics;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record AnomalySnapshot(Guid Id, long Version, bool Archived,
    Guid BranchId,
    Guid? SnapshotId,
    string RuleCode,
    AnomalyEvaluation Evaluation,
    AnomalyState State,
    AnomalyEvidence? Evidence = null);

public sealed partial class Anomaly
{
    public AnomalySnapshot CaptureState() => new(Id, Version, Archived,
        BranchId,
        SnapshotId,
        RuleCode,
        Evaluation,
        State,
        Evidence);
    public static Anomaly Restore(AnomalySnapshot state) => new(state);
    private Anomaly(AnomalySnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        BranchId = state.BranchId;
        SnapshotId = state.SnapshotId;
        RuleCode = state.RuleCode;
        Evaluation = state.Evaluation;
        State = state.State;
        Evidence = state.Evidence;
    }
}
