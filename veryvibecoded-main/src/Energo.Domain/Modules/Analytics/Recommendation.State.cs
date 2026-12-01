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
public sealed record RecommendationSnapshot(Guid Id, long Version, bool Archived,
    Guid BranchId,
    Guid CalculationSnapshotId,
    string Explanation,
    SavingEstimate Estimate,
    IReadOnlyList<Guid> EvidenceIds,
    string? ExclusionGroup,
    RecommendationState State);

public sealed partial class Recommendation
{
    public RecommendationSnapshot CaptureState() => new(Id, Version, Archived,
        BranchId,
        CalculationSnapshotId,
        Explanation,
        Estimate,
        Rules.Snapshot(EvidenceIds),
        ExclusionGroup is null ? null : ExclusionGroup,
        State);
    public static Recommendation Restore(RecommendationSnapshot state) => new(state);
    private Recommendation(RecommendationSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        BranchId = state.BranchId;
        CalculationSnapshotId = state.CalculationSnapshotId;
        Explanation = state.Explanation;
        Estimate = state.Estimate;
        EvidenceIds = Rules.Snapshot(state.EvidenceIds);
        ExclusionGroup = state.ExclusionGroup is null ? null : state.ExclusionGroup;
        State = state.State;
    }
}
