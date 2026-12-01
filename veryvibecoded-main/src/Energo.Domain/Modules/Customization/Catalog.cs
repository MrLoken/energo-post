using Energo.Domain.Common;
using Energo.Domain.Modules.Calculation;
namespace Energo.Domain.Modules.Customization;

public sealed partial class CatalogItem : AggregateRoot
{
    public Guid CatalogId { get; }
    public string Code { get; }
    public string DisplayName { get; private set; }
    public Guid? SchemaId { get; private set; }
    public IReadOnlyDictionary<Guid, FieldValue> Fields { get; private set; }

    public CatalogItem(Guid id, Guid catalogId, string code, string displayName, EntitySchema? schema = null,
        IReadOnlyDictionary<Guid, FieldValue>? fields = null) : base(id)
    {
        CatalogId = Rules.Id(catalogId);
        Code = Rules.Text(code);
        DisplayName = Rules.Text(displayName);
        SchemaId = schema?.Id;
        Fields = ValidateFields(schema, fields ?? new Dictionary<Guid, FieldValue>(), true);
    }

    public void Update(string name, EntitySchema? schema, IReadOnlyDictionary<Guid, FieldValue> fields, ChangeContext context)
    {
        EnsureChange(context);
        Rules.Require(SchemaId == schema?.Id, "invalidSchema", "The catalog entry schema does not match.");
        var replacement = ValidateFields(schema, fields, false, Fields);
        DisplayName = Rules.Text(name);
        Fields = replacement;
        Changed("catalogItemRenamed", context);
    }

    private static IReadOnlyDictionary<Guid, FieldValue> ValidateFields(EntitySchema? schema,
        IReadOnlyDictionary<Guid, FieldValue> fields, bool defaults, IReadOnlyDictionary<Guid, FieldValue>? previous = null)
    {
        if (schema is null)
            Rules.Require(fields.Count == 0, "unknownField", "These entries have no declared extension fields.");
        else
            Rules.Require(fields.Keys.All(id => schema.Fields.TryGetValue(id, out var field) && field.Editable && !field.Computed),
                "fieldNotEditable", "The field is unknown or is not editable.");
        var candidate = fields.ToDictionary();
        if (schema is not null && previous is not null)
            foreach (var (id, value) in previous)
                if (!schema.Fields[id].Editable || schema.Fields[id].Computed)
                    candidate.Add(id, value);
        return schema?.Validate(candidate, defaults)
            ?? new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, FieldValue>(candidate);
    }

    public void Rename(string displayName, ChangeContext context)
    { EnsureChange(context); DisplayName = Rules.Text(displayName); Changed("catalogItemRenamed", context); }
    public void Retire(ChangeContext context) => Archive(context);
}
public sealed partial class ResourceDefinition : AggregateRoot
{
    public string Code { get; }
    public string DisplayName { get; private set; }
    public Unit BaseUnit { get; }
    public ResourceDefinition(Guid id, string code, string displayName, Unit baseUnit) : base(id)
    { Code = Rules.Text(code); DisplayName = Rules.Text(displayName); BaseUnit = baseUnit; }
    public void Rename(string displayName, ChangeContext context)
    { EnsureChange(context); DisplayName = Rules.Text(displayName); Changed("resourceRenamed", context); }
    public void Retire(ChangeContext context) => Archive(context);
}
