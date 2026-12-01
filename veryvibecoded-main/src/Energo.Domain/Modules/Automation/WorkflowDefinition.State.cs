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
namespace Energo.Domain.Modules.Automation;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record WorkflowDefinitionSnapshot(Guid Id, long Version, bool Archived,
    Guid TypeId,
    DefinitionState State,
    IReadOnlyList<WorkflowState> States,
    IReadOnlyList<WorkflowTransition> Transitions);

public sealed partial class WorkflowDefinition
{
    public WorkflowDefinitionSnapshot CaptureState() => new(Id, Version, Archived,
        TypeId,
        State,
        Rules.Snapshot(States),
        Rules.Snapshot(Transitions));
    public static WorkflowDefinition Restore(WorkflowDefinitionSnapshot state) => new(state);
    private WorkflowDefinition(WorkflowDefinitionSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        TypeId = state.TypeId;
        State = state.State;
        States = Rules.Snapshot(state.States);
        Transitions = Rules.Snapshot(state.Transitions);
    }
}
