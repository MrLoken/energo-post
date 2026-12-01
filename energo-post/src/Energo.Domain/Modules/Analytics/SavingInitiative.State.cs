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
public sealed record SavingInitiativeSnapshot(Guid Id, long Version, bool Archived,
    Guid RecommendationId,
    SavingEstimate Expected,
    InitiativeState State,
    decimal? ActualInvestment,
    SavingAssessment? Assessment);

public sealed partial class SavingInitiative
{
    public SavingInitiativeSnapshot CaptureState() => new(Id, Version, Archived,
        RecommendationId,
        Expected,
        State,
        ActualInvestment is null ? null : ActualInvestment,
        Assessment is null ? null : Assessment);
    public static SavingInitiative Restore(SavingInitiativeSnapshot state) => new(state);
    private SavingInitiative(SavingInitiativeSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        RecommendationId = state.RecommendationId;
        Expected = state.Expected;
        State = state.State;
        ActualInvestment = state.ActualInvestment is null ? null : state.ActualInvestment;
        Assessment = state.Assessment is null ? null : state.Assessment;
    }
}
