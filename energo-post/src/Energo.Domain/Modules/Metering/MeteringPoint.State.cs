using System.Collections.ObjectModel;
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
namespace Energo.Domain.Modules.Metering;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record MeteringPointSnapshot(Guid Id, long Version, bool Archived,
    Guid ResourceId,
    Guid? ParentId,
    PointPurpose Purpose,
    IReadOnlyList<Guid> BranchIds,
    Timeline<PrimarySource> Source,
    string? Name = null, Guid? UnitId = null, IReadOnlyDictionary<Guid, FieldValue>? Fields = null);

public sealed partial class MeteringPoint
{
    public MeteringPointSnapshot CaptureState() => new(Id, Version, Archived,
        ResourceId,
        ParentId is null ? null : ParentId,
        Purpose,
        Rules.Snapshot(BranchIds),
        Source, Name, UnitId, Fields);
    public static MeteringPoint Restore(MeteringPointSnapshot state) => new(state);
    private MeteringPoint(MeteringPointSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        ResourceId = state.ResourceId;
        ParentId = state.ParentId is null ? null : state.ParentId;
        Purpose = state.Purpose;
        BranchIds = Rules.Snapshot(state.BranchIds);
        Source = state.Source;
        Name = state.Name;
        UnitId = state.UnitId;
        Fields = new ReadOnlyDictionary<Guid, FieldValue>(state.Fields?.ToDictionary() ?? []);
    }
}
