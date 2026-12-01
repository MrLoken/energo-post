using Energo.Domain.Common;
using Energo.Domain.Modules.Customization;
namespace Energo.Domain.Modules.Automation;

public sealed record WorkflowState(string Id, bool Initial, bool Terminal);
public sealed record WorkflowTransition
{
    public string Id { get; }
    public string From { get; }
    public string To { get; }
    public string Permission { get; }
    public IReadOnlyList<Guid> RequiredFields { get; }
    public bool RequiresDifferentActor { get; }
    public Guid? GuardScriptId { get; }
    public WorkflowTransition(string id, string from, string to, string permission, IEnumerable<Guid> requiredFields, bool requiresDifferentActor = false, Guid? guardScriptId = null)
    {
        Id = Rules.Text(id, 100); From = Rules.Text(from, 100); To = Rules.Text(to, 100); Permission = Rules.Text(permission, 100);
        RequiredFields = Rules.Ids(requiredFields); RequiresDifferentActor = requiresDifferentActor; GuardScriptId = guardScriptId is { } g ? Rules.Id(g) : null;
    }
}
public sealed partial class WorkflowDefinition : AggregateRoot
{
    public Guid TypeId { get; }
    public DefinitionState State { get; private set; }
    public IReadOnlyList<WorkflowState> States { get; }
    public IReadOnlyList<WorkflowTransition> Transitions { get; }
    public WorkflowDefinition(Guid id, Guid typeId, IEnumerable<WorkflowState> states, IEnumerable<WorkflowTransition> transitions) : base(id)
    { TypeId = Rules.Id(typeId); States = Rules.Snapshot(states); Transitions = Rules.Snapshot(transitions); }
    public void Publish(ChangeContext context)
    {
        EnsureChange(context); Rules.Require(State == DefinitionState.Draft, "immutableDefinition", "Only draft can publish.");
        Rules.Require(States.Count(s => s.Initial) == 1 && States.Any(s => s.Terminal) && States.Select(s => s.Id).Distinct().Count() == States.Count && Transitions.Select(t => t.Id).Distinct().Count() == Transitions.Count,
            "invalidWorkflow", "Workflow requires one initial state, a terminal state and unique identifiers.");
        foreach (var state in States) Rules.Text(state.Id, 100);
        foreach (var t in Transitions) Rules.Require(States.Any(s => s.Id == t.From && !s.Terminal) && States.Any(s => s.Id == t.To), "invalidTransition", "Unknown state or transition from a terminal state.");
        var reachable = new HashSet<string> { States.Single(s => s.Initial).Id };
        while (true) { var before = reachable.Count; foreach (var t in Transitions.Where(t => reachable.Contains(t.From))) reachable.Add(t.To); if (before == reachable.Count) break; }
        Rules.Require(reachable.Count == States.Count, "unreachableState", "Every state must be reachable.");
        State = DefinitionState.Published; Changed("workflowPublished", context);
    }
    public void Retire(ChangeContext context)
    { EnsureChange(context); Rules.Require(State == DefinitionState.Published, "invalidState", "Publish before retirement."); State = DefinitionState.Retired; Changed("workflowRetired", context); }
}
public sealed partial class WorkflowInstance : AggregateRoot
{
    public Guid RecordId { get; }
    public Guid TypeId { get; }
    public Guid DefinitionId { get; private set; }
    public string State { get; private set; }
    public Guid? LastActorId { get; private set; }
    public WorkflowInstance(Guid id, Guid recordId, WorkflowDefinition definition) : base(id)
    {
        Rules.Require(definition.State == DefinitionState.Published, "unpublishedWorkflow", "Start from a published definition.");
        RecordId = Rules.Id(recordId); TypeId = definition.TypeId; DefinitionId = definition.Id; State = definition.States.Single(s => s.Initial).Id;
    }
    public void Transition(WorkflowDefinition definition, string transitionId, IReadOnlySet<string> grantedPermissions,
        IReadOnlyDictionary<Guid, FieldValue> candidateFields, bool guardAllowed, ChangeContext context)
    {
        EnsureChange(context); Rules.Require(definition.Id == DefinitionId, "definitionMismatch", "Instance uses its pinned definition.");
        var transition = definition.Transitions.SingleOrDefault(t => t.Id == transitionId && t.From == State)
            ?? throw new DomainException("invalidTransition", "Transition is unavailable from the current state.");
        Rules.Require(grantedPermissions.Contains(transition.Permission), "forbidden", "Transition permission is required.");
        Rules.Require(!transition.RequiresDifferentActor || LastActorId != context.ActorId, "separationOfDuties", "Sequential approval requires another actor.");
        Rules.Require(transition.RequiredFields.All(f => candidateFields.TryGetValue(f, out var value) && value is not NullValue), "requiredField", "Transition requires non-null fields.");
        Rules.Require(transition.GuardScriptId is null || guardAllowed, "guardRejected", "Transition guard rejected the candidate.");
        State = transition.To; LastActorId = context.ActorId; Changed("workflowTransitioned", context);
    }
    public void Migrate(WorkflowDefinition target, IReadOnlyDictionary<string, string> stateMap, ChangeContext context)
    {
        EnsureChange(context); Rules.Require(target.TypeId == TypeId && target.Id != DefinitionId && target.State == DefinitionState.Published, "invalidMigrationTarget", "Use another published definition of the same type.");
        Rules.Require(stateMap.TryGetValue(State, out var next) && target.States.Any(s => s.Id == next), "missingStateMapping", "Explicit mapping of the current state is required.");
        DefinitionId = target.Id; State = next!; Changed("workflowMigrated", context);
    }
}
