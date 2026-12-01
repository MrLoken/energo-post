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
namespace Energo.Domain.Modules.Customization;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record EntitySchemaSnapshot(Guid Id, long Version, bool Archived,
    Guid TypeId,
    int SchemaVersion,
    string DisplayName,
    DefinitionState State,
    IReadOnlyDictionary<Guid, FieldDefinition> Fields);

public sealed partial class EntitySchema
{
    public EntitySchemaSnapshot CaptureState() => new(Id, Version, Archived,
        TypeId,
        SchemaVersion,
        DisplayName,
        State,
        new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, FieldDefinition>(Fields.ToDictionary()));
    public static EntitySchema Restore(EntitySchemaSnapshot state) => new(state);
    private EntitySchema(EntitySchemaSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        TypeId = state.TypeId;
        SchemaVersion = state.SchemaVersion;
        DisplayName = state.DisplayName;
        State = state.State;
        Fields = new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, FieldDefinition>(state.Fields.ToDictionary());
    }
}
