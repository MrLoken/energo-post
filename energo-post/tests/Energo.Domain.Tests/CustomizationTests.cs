using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Automation;
using Xunit;
using static Energo.Domain.Tests.TestData;
namespace Energo.Domain.Tests;

public sealed class CustomizationTests
{
    private static EntitySchema Schema(params FieldDefinition[] fields)
    { var schema = new EntitySchema(Guid.NewGuid(), Actor, 1, "Inspection", fields); schema.Publish(Change(schema)); return schema; }
    private static ScriptDefinition Script(ScriptEntryPoint point)
    { var script = new ScriptDefinition(Guid.NewGuid(), "return {}", "5.2", "1", [point], []); script.MarkValidated(script.Hash, true, true, Change(script)); script.Publish(Change(script)); return script; }
    [Fact] public void Published_schema_is_immutable()
    { var schema = Schema(new FieldDefinition(Other, "Title", FieldKind.Text)); Error("immutableDefinition", () => schema.Edit("Changed", [], Change(schema))); Assert.Single(schema.Fields); }
    [Fact] public void Required_nullable_and_missing_are_distinct()
    {
        var schema = Schema(new FieldDefinition(Other, "Result", FieldKind.Text, required: true, nullable: true));
        Error("requiredField", () => new CustomRecord(Guid.NewGuid(), schema, AccessScope.Network(), new Dictionary<Guid, FieldValue>()));
        var record = new CustomRecord(Guid.NewGuid(), schema, AccessScope.Network(), new Dictionary<Guid, FieldValue> { [Other] = new NullValue() }); Assert.IsType<NullValue>(record.Values[Other]);
    }
    [Fact] public void Script_can_only_patch_current_record_and_declared_fields()
    {
        var field = new FieldDefinition(Other, "Saving", FieldKind.Number, editable: false, computed: true);
        var schema = Schema(field); var record = new CustomRecord(Guid.NewGuid(), schema, AccessScope.Network(), new Dictionary<Guid, FieldValue>());
        var values = new Dictionary<Guid, FieldValue> { [Other] = new NumberValue(100) };
        Error("crossRecordWrite", () => record.ApplyScript(schema, new(Guid.NewGuid(), record.Version, values), new HashSet<Guid> { Other }, Change(record)));
        Error("forbiddenScriptField", () => record.ApplyScript(schema, new(record.Id, record.Version, values), new HashSet<Guid>(), Change(record)));
        record.ApplyScript(schema, new(record.Id, record.Version, values), new HashSet<Guid> { Other }, Change(record)); Assert.Equal(new NumberValue(100), record.Values[Other]);
    }
    [Fact] public void User_cannot_change_computed_field_and_script_cannot_apply_stale_snapshot()
    {
        var schema = Schema(new FieldDefinition(Other, "Saving", FieldKind.Number, editable: false, computed: true));
        var record = new CustomRecord(Guid.NewGuid(), schema, AccessScope.Network(), new Dictionary<Guid, FieldValue>()); var values = new Dictionary<Guid, FieldValue> { [Other] = new NumberValue(1) };
        Error("fieldNotEditable", () => record.Update(schema, values, Change(record)));
        Error("versionConflict", () => record.ApplyScript(schema, new(record.Id, 99, values), new HashSet<Guid> { Other }, Change(record)));
    }
    [Fact] public void Failed_migration_preserves_schema_values_and_history()
    {
        var schema = Schema(new FieldDefinition(Other, "Value", FieldKind.Text)); var record = new CustomRecord(Guid.NewGuid(), schema, AccessScope.Network(), new Dictionary<Guid, FieldValue> { [Other] = new TextValue("original") });
        var target = Schema(new FieldDefinition(Other, "Renamed", FieldKind.Number, required: true));
        Error("invalidFieldValue", () => record.Migrate(target, record.Values, Change(record)));
        Assert.Equal(schema.Id, record.SchemaId); Assert.Empty(record.MigrationHistory);
        record.Migrate(target, new Dictionary<Guid, FieldValue> { [Other] = new NumberValue(1) }, Change(record));
        Assert.Equal(new TextValue("original"), record.MigrationHistory[0].Values[Other]);
    }
    [Fact] public void Input_dictionary_mutation_does_not_change_record()
    {
        var schema = Schema(new FieldDefinition(Other, "Title", FieldKind.Text)); var values = new Dictionary<Guid, FieldValue> { [Other] = new TextValue("old") };
        var record = new CustomRecord(Guid.NewGuid(), schema, AccessScope.Network(), values); values[Other] = new TextValue("tampered"); Assert.Equal(new TextValue("old"), record.Values[Other]);
    }
    [Fact] public void Unknown_fields_and_wrong_reference_types_are_rejected()
    {
        var schema = Schema(new FieldDefinition(Other, "Reference", FieldKind.Reference, referenceTypeId: Actor));
        Error("unknownField", () => schema.Validate(new Dictionary<Guid, FieldValue> { [Actor] = new BooleanValue(true) }, false));
        Error("invalidFieldValue", () => schema.Validate(new Dictionary<Guid, FieldValue> { [Other] = new ReferenceValue(Other, Actor) }, false));
    }
    [Fact] public void Editing_script_invalidates_previous_validation()
    {
        var script = new ScriptDefinition(Guid.NewGuid(), "return {}", "5.2", "1", [ScriptEntryPoint.Compute], []); var oldHash = script.Hash;
        script.MarkValidated(oldHash, true, true, Change(script)); script.Edit("return {x=1}", Change(script));
        Error("unvalidatedScript", () => script.Publish(Change(script)));
        Error("scriptValidationFailed", () => script.MarkValidated(oldHash, true, true, Change(script)));
    }
    [Fact] public void Background_binding_requires_service_subject()
    { var script = Script(ScriptEntryPoint.OnEvent); Error("missingServiceSubject", () => new ScriptBinding(Guid.NewGuid(), Actor, script, ScriptEntryPoint.OnEvent, [], [], 1)); }
    [Fact] public void Field_writers_cannot_conflict_or_depend_on_themselves()
    {
        var script = Script(ScriptEntryPoint.Compute); var a = new ScriptBinding(Guid.NewGuid(), Actor, script, ScriptEntryPoint.Compute, [Other], [], 1);
        var b = new ScriptBinding(Guid.NewGuid(), Actor, script, ScriptEntryPoint.Compute, [Other], [], 2);
        Error("conflictingFieldWriters", () => ScriptBinding.ValidateSet([a, b]));
        var cycle = new ScriptBinding(Guid.NewGuid(), Actor, script, ScriptEntryPoint.Compute, [Other], [Other], 1);
        Error("cyclicDependency", () => ScriptBinding.ValidateSet([cycle]));
    }
    [Fact] public void Own_event_does_not_retrigger_binding()
    { var script = Script(ScriptEntryPoint.OnEvent); var binding = new ScriptBinding(Guid.NewGuid(), Actor, script, ScriptEntryPoint.OnEvent, [], [], 1, Other); Assert.False(binding.ShouldHandle(binding.Id)); Assert.True(binding.ShouldHandle(null)); }
    [Fact] public void Oversized_query_is_rejected_instead_of_truncated()
    {
        var filter = new QueryGroup(true, Enumerable.Range(0, 100).Select(_ => new QueryPredicate("area", "gt", "0")));
        Error("queryLimitExceeded", () => QueryLimits.Validate(filter, 0, 100, new HashSet<string> { "area" }));
        QueryFilter deep = new QueryPredicate("area", "gt", "0"); for (var i = 0; i < 16; i++) deep = new QueryGroup(true, [deep]);
        Error("queryLimitExceeded", () => QueryLimits.Validate(deep, 0, 100, new HashSet<string> { "area" }));
    }
    [Fact] public void Process_checks_required_fields_guard_and_sequential_approval()
    {
        var definition = new WorkflowDefinition(Guid.NewGuid(), Actor, [new("draft", true, false), new("review", false, false), new("done", false, true)],
            [new("submit", "draft", "review", "submit", [Other]), new("approve", "review", "done", "approve", [], true, Guid.NewGuid())]); definition.Publish(Change(definition));
        var process = new WorkflowInstance(Guid.NewGuid(), Other, definition); var permissions = new HashSet<string> { "submit", "approve" };
        Error("requiredField", () => process.Transition(definition, "submit", permissions, new Dictionary<Guid, FieldValue>(), true, Change(process)));
        process.Transition(definition, "submit", permissions, new Dictionary<Guid, FieldValue> { [Other] = new TextValue("ready") }, true, Change(process));
        Error("separationOfDuties", () => process.Transition(definition, "approve", permissions, new Dictionary<Guid, FieldValue>(), true, Change(process)));
        Error("guardRejected", () => process.Transition(definition, "approve", permissions, new Dictionary<Guid, FieldValue>(), false, Change(process, Other)));
        process.Transition(definition, "approve", permissions, new Dictionary<Guid, FieldValue>(), true, Change(process, Other)); Assert.Equal("done", process.State);
    }
}
