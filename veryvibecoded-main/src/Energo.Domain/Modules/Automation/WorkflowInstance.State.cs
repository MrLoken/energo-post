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
public sealed record WorkflowInstanceSnapshot(Guid Id, long Version, bool Archived,
    Guid RecordId,
    Guid TypeId,
    Guid DefinitionId,
    string State,
    Guid? LastActorId);

public sealed partial class WorkflowInstance
{
    public WorkflowInstanceSnapshot CaptureState() => new(Id, Version, Archived,
        RecordId,
        TypeId,
        DefinitionId,
        State,
        LastActorId is null ? null : LastActorId);
    public static WorkflowInstance Restore(WorkflowInstanceSnapshot state) => new(state);
    private WorkflowInstance(WorkflowInstanceSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        RecordId = state.RecordId;
        TypeId = state.TypeId;
        DefinitionId = state.DefinitionId;
        State = state.State;
        LastActorId = state.LastActorId is null ? null : state.LastActorId;
    }
}
