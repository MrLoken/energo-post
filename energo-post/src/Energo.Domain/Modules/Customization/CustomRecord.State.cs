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
public sealed record CustomRecordSnapshot(Guid Id, long Version, bool Archived,
    Guid TypeId,
    Guid SchemaId,
    AccessScope Scope,
    IReadOnlyDictionary<Guid, FieldValue> Values,
    IReadOnlyList<CustomRecordMigration> MigrationHistory);

public sealed partial class CustomRecord
{
    public CustomRecordSnapshot CaptureState() => new(Id, Version, Archived,
        TypeId,
        SchemaId,
        Scope,
        new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, FieldValue>(Values.ToDictionary()),
        _history.Select(h => new CustomRecordMigration(h.SchemaId, h.Values)).ToList());
    public static CustomRecord Restore(CustomRecordSnapshot state) => new(state);
    private CustomRecord(CustomRecordSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        TypeId = state.TypeId;
        SchemaId = state.SchemaId;
        Scope = state.Scope;
        Values = new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, FieldValue>(state.Values.ToDictionary());
        _history.AddRange(state.MigrationHistory.Select(h => (h.SchemaId, h.Values)));
    }
}
