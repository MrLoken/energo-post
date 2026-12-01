using System.Security.Cryptography;
using System.Text;
using Energo.Domain.Common;
namespace Energo.Domain.Modules.Automation;

public enum ScriptState { Draft, Validated, Published, Retired }
public enum ScriptEntryPoint { Validate, Compute, CanTransition, OnEvent, Scheduled }
public sealed partial class ScriptDefinition : AggregateRoot
{
    public string Code { get; private set; }
    public string Hash { get; private set; }
    public string LanguageVersion { get; }
    public string HostApiVersion { get; }
    public ScriptState State { get; private set; }
    public IReadOnlyList<ScriptEntryPoint> EntryPoints { get; }
    public IReadOnlyList<Guid> QueryIds { get; }
    public ScriptDefinition(Guid id, string code, string languageVersion, string hostApiVersion, IEnumerable<ScriptEntryPoint> entryPoints, IEnumerable<Guid> queryIds) : base(id)
    {
        Code = ValidateCode(code); Hash = ComputeHash(code); LanguageVersion = Rules.Text(languageVersion); HostApiVersion = Rules.Text(hostApiVersion);
        EntryPoints = Rules.Snapshot(entryPoints.Select(Rules.EnumValue).Distinct()); QueryIds = Rules.Ids(queryIds, 20);
        Rules.Require(EntryPoints.Count > 0, "missingEntryPoint", "Script needs an entry point.");
    }
    public void Edit(string code, ChangeContext context)
    {
        EnsureChange(context); Rules.Require(State is ScriptState.Draft or ScriptState.Validated, "immutableDefinition", "Published script cannot change.");
        Code = ValidateCode(code); Hash = ComputeHash(code); State = ScriptState.Draft; Changed("scriptEdited", context);
    }
    public void MarkValidated(string testedHash, bool syntaxPassed, bool dryRunPassed, ChangeContext context)
    {
        EnsureChange(context); Rules.Require(State is ScriptState.Draft or ScriptState.Validated, "immutableDefinition", "Cannot validate published code.");
        Rules.Require(testedHash == Hash && syntaxPassed && dryRunPassed, "scriptValidationFailed", "Syntax and dry-run must pass for this code hash.");
        State = ScriptState.Validated; Changed("scriptValidated", context);
    }
    public void Publish(ChangeContext context)
    { EnsureChange(context); Rules.Require(State == ScriptState.Validated, "unvalidatedScript", "Validate current code before publication."); State = ScriptState.Published; Changed("scriptPublished", context); }
    public void Retire(ChangeContext context)
    { EnsureChange(context); Rules.Require(State == ScriptState.Published, "invalidState", "Publish before retirement."); State = ScriptState.Retired; Changed("scriptRetired", context); }
    private static string ValidateCode(string code)
    { Rules.Require(!string.IsNullOrWhiteSpace(code) && Encoding.UTF8.GetByteCount(code) <= 65536, "scriptSize", "Script must contain 1..65536 UTF-8 bytes."); return code; }
    private static string ComputeHash(string code) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
}
public sealed record ScriptBinding
{
    public Guid Id { get; }
    public Guid TypeId { get; }
    public Guid ScriptId { get; }
    public ScriptEntryPoint EntryPoint { get; }
    public Guid? ServiceSubjectId { get; }
    public int Order { get; }
    public IReadOnlyList<Guid> WriteFields { get; }
    public IReadOnlyList<Guid> DependsOnFields { get; }
    public ScriptBinding(Guid id, Guid typeId, ScriptDefinition script, ScriptEntryPoint entryPoint, IEnumerable<Guid> writeFields,
        IEnumerable<Guid> dependsOnFields, int order, Guid? serviceSubjectId = null)
    {
        Id = Rules.Id(id); TypeId = Rules.Id(typeId); ScriptId = script.Id; EntryPoint = Rules.EnumValue(entryPoint);
        Rules.Require(script.State == ScriptState.Published && script.EntryPoints.Contains(entryPoint), "invalidScriptBinding", "Use a published script with this entry point.");
        ServiceSubjectId = serviceSubjectId is { } s ? Rules.Id(s) : null;
        Rules.Require(entryPoint is not (ScriptEntryPoint.OnEvent or ScriptEntryPoint.Scheduled) || serviceSubjectId.HasValue, "missingServiceSubject", "Background execution requires an explicit subject.");
        WriteFields = Rules.Ids(writeFields); DependsOnFields = Rules.Ids(dependsOnFields); Order = order;
        Rules.Require(entryPoint is not (ScriptEntryPoint.Validate or ScriptEntryPoint.CanTransition) || WriteFields.Count == 0, "readOnlyEntryPoint", "Validation and transition guards cannot write fields.");
    }
    public bool ShouldHandle(Guid? originBindingId) => originBindingId != Id;
    public static void ValidateSet(IEnumerable<ScriptBinding> bindings)
    {
        foreach (var group in bindings.GroupBy(b => b.TypeId))
        {
            var list = group.ToArray();
            Rules.Require(list.Select(b => b.Order).Distinct().Count() == list.Length, "ambiguousHandlerOrder", "Handler order must be explicit and unique.");
            var writers = new Dictionary<Guid, ScriptBinding>();
            foreach (var b in list) foreach (var field in b.WriteFields)
                Rules.Require(writers.TryAdd(field, b), "conflictingFieldWriters", "Each computed field has one writer.");
            var visiting = new HashSet<Guid>(); var visited = new HashSet<Guid>();
            void Visit(ScriptBinding b)
            {
                if (visited.Contains(b.Id)) return;
                Rules.Require(visiting.Add(b.Id), "cyclicDependency", "Computed field dependencies form a cycle.");
                foreach (var f in b.DependsOnFields) if (writers.TryGetValue(f, out var parent))
                { Visit(parent); Rules.Require(parent.Order < b.Order, "invalidHandlerOrder", "Dependency must execute before its consumer."); }
                visiting.Remove(b.Id); visited.Add(b.Id);
            }
            foreach (var b in list) Visit(b);
        }
    }
}

public abstract record QueryFilter;
public sealed record QueryPredicate(string FieldId, string Operator, string Value) : QueryFilter;
public sealed record QueryGroup : QueryFilter
{
    public bool IsAnd { get; }
    public IReadOnlyList<QueryFilter> Children { get; }
    public QueryGroup(bool isAnd, IEnumerable<QueryFilter> children) { IsAnd = isAnd; Children = Rules.Snapshot(children); }
}
public static class QueryLimits
{
    public static void Validate(QueryFilter filter, int relationHops, int resultLimit, IReadOnlySet<string> allowedFields)
    {
        Rules.Require(relationHops is >= 0 and <= 3 && resultLimit is > 0 and <= 10000, "queryLimitExceeded", "Query exceeds joins or row limits.");
        var count = 0;
        void Visit(QueryFilter node, int depth)
        {
            Rules.Require(++count <= 100 && depth <= 16, "queryLimitExceeded", "Query exceeds depth/node limits.");
            switch (node)
            {
                case QueryPredicate p:
                    Rules.Require(allowedFields.Contains(p.FieldId) && p.Operator is "eq" or "ne" or "gt" or "gte" or "lt" or "lte" or "contains" or "isNull", "invalidQueryField", "Unknown field or operator."); break;
                case QueryGroup g:
                    Rules.Require(g.Children.Count > 0, "emptyQueryGroup", "Empty filter group is not allowed."); foreach (var child in g.Children) Visit(child, depth + 1); break;
                default: throw new DomainException("invalidQueryNode", "Unknown filter node.");
            }
        }
        Visit(filter, 1);
    }
}
