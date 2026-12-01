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
public sealed record EquipmentSnapshot(Guid Id, long Version, bool Archived,
    Guid BranchId,
    Guid? SpaceId,
    Guid TypeId,
    string Name,
    string? SerialNumber,
    DateOnly? InstalledOn, Guid? SchemaId = null, IReadOnlyDictionary<Guid, FieldValue>? Fields = null,
    IReadOnlyList<Guid>? FileIds = null);

public sealed partial class Equipment
{
    public EquipmentSnapshot CaptureState() => new(Id, Version, Archived,
        BranchId,
        SpaceId is null ? null : SpaceId,
        TypeId,
        Name,
        SerialNumber is null ? null : SerialNumber,
        InstalledOn, SchemaId, Fields, FileIds);
    public static Equipment Restore(EquipmentSnapshot state) => new(state);
    private Equipment(EquipmentSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        BranchId = state.BranchId;
        SpaceId = state.SpaceId is null ? null : state.SpaceId;
        TypeId = state.TypeId;
        Name = state.Name;
        SerialNumber = state.SerialNumber is null ? null : state.SerialNumber;
        InstalledOn = state.InstalledOn;
        SchemaId = state.SchemaId;
        if (state.Fields is not null) SetFields(state.Fields);
        FileIds = Rules.Snapshot(state.FileIds ?? []);
    }
}
