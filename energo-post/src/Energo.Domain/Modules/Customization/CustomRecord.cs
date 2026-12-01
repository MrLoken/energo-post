using System.Text;
using System.Collections.ObjectModel;
using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
namespace Energo.Domain.Modules.Customization;

public enum DefinitionState { Draft, Published, Retired }
public enum FieldKind { Text, Number, Date, Boolean, Reference }
public abstract record FieldValue;
public sealed record TextValue(string Value) : FieldValue;
public sealed record NumberValue(decimal Value) : FieldValue;
public sealed record DateValue(DateOnly Value) : FieldValue;
public sealed record BooleanValue(bool Value) : FieldValue;
public sealed record ReferenceValue(Guid TypeId, Guid RecordId) : FieldValue;
public sealed record NullValue : FieldValue;

public sealed record FieldDefinition
{
    public Guid Id { get; }
    public string Name { get; }
    public FieldKind Kind { get; }
    public bool Required { get; }
    public bool Nullable { get; }
    public bool Editable { get; }
    public bool Computed { get; }
    public bool Filterable { get; }
    public decimal? Minimum { get; }
    public decimal? Maximum { get; }
    public int MaxLength { get; }
    public Guid? ReferenceTypeId { get; }
    public Guid? UnitId { get; }
    public FieldValue? DefaultValue { get; }
    public FieldDefinition(Guid id, string name, FieldKind kind, bool required = false, bool nullable = false, bool editable = true, bool computed = false,
        bool filterable = false, decimal? minimum = null, decimal? maximum = null, int maxLength = 4000, Guid? referenceTypeId = null, Guid? unitId = null, FieldValue? defaultValue = null)
    {
        Id = Rules.Id(id); Name = Rules.Text(name); Kind = Rules.EnumValue(kind); Required = required; Nullable = nullable; Editable = editable; Computed = computed; Filterable = filterable;
        Rules.Require(!computed || !editable, "computedEditable", "Computed fields cannot be user editable.");
        Rules.Require(minimum is null || maximum is null || minimum <= maximum, "invalidRange", "Minimum exceeds maximum.");
        Rules.Require(maxLength is > 0 and <= 100000, "invalidLength", "Invalid text length limit.");
        Rules.Require((kind == FieldKind.Reference) == referenceTypeId.HasValue, "invalidReferenceType", "Reference fields require a target type.");
        Rules.Require(kind == FieldKind.Number || minimum is null && maximum is null && unitId is null, "invalidNumericConstraint", "Numeric constraints require a number field.");
        Minimum = minimum; Maximum = maximum; MaxLength = maxLength; ReferenceTypeId = referenceTypeId is { } type ? Rules.Id(type) : null;
        UnitId = unitId is { } unit ? Rules.Id(unit) : null; DefaultValue = defaultValue;
        if (defaultValue is not null) Validate(defaultValue);
    }
    public void Validate(FieldValue value)
    {
        if (value is NullValue) { Rules.Require(Nullable, "nullNotAllowed", $"Field {Id} is not nullable."); return; }
        var valid = (Kind, value) switch
        {
            (FieldKind.Text, TextValue t) => t.Value is not null && t.Value.EnumerateRunes().Count() <= MaxLength,
            (FieldKind.Number, NumberValue n) => Rules.Decimal(n.Value) == n.Value && (Minimum is null || n.Value >= Minimum) && (Maximum is null || n.Value <= Maximum),
            (FieldKind.Date, DateValue) => true,
            (FieldKind.Boolean, BooleanValue) => true,
            (FieldKind.Reference, ReferenceValue r) => r.RecordId != Guid.Empty && r.TypeId == ReferenceTypeId,
            _ => false
        };
        Rules.Require(valid, "invalidFieldValue", $"Field {Id} has an invalid type or value.");
    }
}
public sealed partial class EntitySchema : AggregateRoot
{
    public Guid TypeId { get; }
    public int SchemaVersion { get; }
    public string DisplayName { get; private set; }
    public DefinitionState State { get; private set; }
    public IReadOnlyDictionary<Guid, FieldDefinition> Fields { get; private set; }
    public EntitySchema(Guid id, Guid typeId, int schemaVersion, string displayName, IEnumerable<FieldDefinition> fields) : base(id)
    {
        TypeId = Rules.Id(typeId); Rules.Require(schemaVersion > 0, "invalidVersion", "Schema version must be positive."); SchemaVersion = schemaVersion;
        DisplayName = Rules.Text(displayName); Fields = Build(fields);
    }
    private static IReadOnlyDictionary<Guid, FieldDefinition> Build(IEnumerable<FieldDefinition> fields)
    {
        var list = fields.ToArray(); Rules.Require(list.Select(f => f.Id).Distinct().Count() == list.Length, "duplicateField", "Field IDs must be unique.");
        return new ReadOnlyDictionary<Guid, FieldDefinition>(list.ToDictionary(f => f.Id));
    }
    public void Edit(string name, IEnumerable<FieldDefinition> fields, ChangeContext context)
    { EnsureChange(context); Rules.Require(State == DefinitionState.Draft, "immutableDefinition", "Published schema is immutable."); var n = Rules.Text(name); var f = Build(fields); DisplayName = n; Fields = f; Changed("schemaEdited", context); }
    public void Publish(ChangeContext context)
    { EnsureChange(context); Rules.Require(State == DefinitionState.Draft, "invalidState", "Only a draft can be published."); State = DefinitionState.Published; Changed("schemaPublished", context); }
    public void Retire(ChangeContext context)
    { EnsureChange(context); Rules.Require(State == DefinitionState.Published, "invalidState", "Only published schema can retire."); State = DefinitionState.Retired; Changed("schemaRetired", context); }
    public IReadOnlyDictionary<Guid, FieldValue> Validate(IReadOnlyDictionary<Guid, FieldValue> values, bool applyDefaults)
    {
        var result = values.ToDictionary();
        foreach (var pair in values)
        { Rules.Require(Fields.ContainsKey(pair.Key), "unknownField", "Unknown field."); Fields[pair.Key].Validate(pair.Value); }
        foreach (var field in Fields.Values)
        {
            if (!result.ContainsKey(field.Id) && applyDefaults && field.DefaultValue is { } value) result.Add(field.Id, value);
            Rules.Require(!field.Required || result.ContainsKey(field.Id), "requiredField", $"Field {field.Id} is required.");
        }
        return new ReadOnlyDictionary<Guid, FieldValue>(result);
    }
}
public sealed record ScriptPatch
{
    public Guid TargetId { get; }
    public long ExpectedVersion { get; }
    public IReadOnlyDictionary<Guid, FieldValue> Fields { get; }
    public ScriptPatch(Guid targetId, long expectedVersion, IReadOnlyDictionary<Guid, FieldValue> fields)
    { TargetId = Rules.Id(targetId); ExpectedVersion = expectedVersion; Fields = new ReadOnlyDictionary<Guid, FieldValue>(fields.ToDictionary()); }
}
public sealed partial class CustomRecord : AggregateRoot
{
    public Guid TypeId { get; }
    public Guid SchemaId { get; private set; }
    public AccessScope Scope { get; }
    public IReadOnlyDictionary<Guid, FieldValue> Values { get; private set; }
    private readonly List<(Guid SchemaId, IReadOnlyDictionary<Guid, FieldValue> Values)> _history = [];
    public IReadOnlyList<(Guid SchemaId, IReadOnlyDictionary<Guid, FieldValue> Values)> MigrationHistory => _history.AsReadOnly();
    public CustomRecord(Guid id, EntitySchema schema, AccessScope scope, IReadOnlyDictionary<Guid, FieldValue> validatedCandidate) : base(id)
    {
        Rules.Require(schema.State == DefinitionState.Published, "unpublishedSchema", "New records require a published schema.");
        TypeId = schema.TypeId; SchemaId = schema.Id; Scope = scope; Values = schema.Validate(validatedCandidate, true);
    }
    public void Update(EntitySchema schema, IReadOnlyDictionary<Guid, FieldValue> patch, ChangeContext context)
    {
        EnsureChange(context); RequireSchema(schema);
        foreach (var id in patch.Keys) Rules.Require(schema.Fields.TryGetValue(id, out var field) && field.Editable && !field.Computed, "fieldNotEditable", "Field is unknown or not user editable.");
        Values = Merge(schema, patch); Changed("customRecordUpdated", context);
    }
    public void ApplyScript(EntitySchema schema, ScriptPatch patch, IReadOnlySet<Guid> allowedFields, ChangeContext context)
    {
        EnsureChange(context); RequireSchema(schema);
        Rules.Require(patch.TargetId == Id, "crossRecordWrite", "Script may only change the current record.");
        Rules.Require(patch.ExpectedVersion == Version, "versionConflict", "Script inputs are stale.");
        Rules.Require(patch.Fields.Keys.All(id => allowedFields.Contains(id) && schema.Fields.ContainsKey(id)), "forbiddenScriptField", "Script writes undeclared or system fields.");
        Values = Merge(schema, patch.Fields); Changed("scriptPatchApplied", context);
    }
    public void Migrate(EntitySchema target, IReadOnlyDictionary<Guid, FieldValue> mappedValues, ChangeContext context)
    {
        EnsureChange(context); Rules.Require(target.TypeId == TypeId && target.Id != SchemaId && target.State == DefinitionState.Published, "invalidMigrationTarget", "Migration requires another published version of the same type.");
        var candidate = target.Validate(mappedValues, true);
        _history.Add((SchemaId, Values)); SchemaId = target.Id; Values = candidate; Changed("customRecordMigrated", context);
    }
    public void Retire(ChangeContext context) => Archive(context);
    private void RequireSchema(EntitySchema schema) => Rules.Require(schema.Id == SchemaId && schema.TypeId == TypeId, "schemaMismatch", "Use the record's pinned schema.");
    private IReadOnlyDictionary<Guid, FieldValue> Merge(EntitySchema schema, IReadOnlyDictionary<Guid, FieldValue> patch)
    { var candidate = Values.ToDictionary(); foreach (var p in patch) candidate[p.Key] = p.Value; return schema.Validate(candidate, false); }
}
