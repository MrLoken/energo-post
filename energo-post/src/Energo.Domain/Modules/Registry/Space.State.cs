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
namespace Energo.Domain.Modules.Registry;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record SpaceSnapshot(Guid Id, long Version, bool Archived,
    Guid BranchId,
    string Name,
    int Floor,
    Timeline<decimal> Area, Guid? SchemaId = null, IReadOnlyDictionary<Guid, FieldValue>? Fields = null);

public sealed partial class Space
{
    public SpaceSnapshot CaptureState() => new(Id, Version, Archived,
        BranchId,
        Name,
        Floor,
        Area, SchemaId, Fields);
    public static Space Restore(SpaceSnapshot state) => new(state);
    private Space(SpaceSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        BranchId = state.BranchId;
        Name = state.Name;
        Floor = state.Floor;
        Area = state.Area;
        SchemaId = state.SchemaId;
        if (state.Fields is not null) SetFields(state.Fields);
    }
}
