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
public sealed record CatalogItemSnapshot(Guid Id, long Version, bool Archived,
    Guid CatalogId,
    string Code,
    string DisplayName, Guid? SchemaId = null, IReadOnlyDictionary<Guid, FieldValue>? Fields = null);

public sealed partial class CatalogItem
{
    public CatalogItemSnapshot CaptureState() => new(Id, Version, Archived,
        CatalogId,
        Code,
        DisplayName, SchemaId, Fields);
    public static CatalogItem Restore(CatalogItemSnapshot state) => new(state);
    private CatalogItem(CatalogItemSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        CatalogId = state.CatalogId;
        Code = state.Code;
        DisplayName = state.DisplayName;
        SchemaId = state.SchemaId;
        Fields = new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, FieldValue>(state.Fields?.ToDictionary() ?? []);
    }
}
