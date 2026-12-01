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
public sealed record BranchSnapshot(Guid Id, long Version, bool Archived,
    string Code,
    string Name,
    Address Address,
    Guid TypeId,
    int Floors,
    IReadOnlyList<Guid> ResponsibleUserIds,
    IReadOnlyList<Guid> PhotoFileIds,
    IReadOnlyList<Guid> DocumentFileIds,
    Timeline<BranchParameters> Parameters, DateOnly? OperationFrom = null, DateOnly? OperationTo = null,
    Guid? SchemaId = null, IReadOnlyDictionary<Guid, FieldValue>? Fields = null);

public sealed partial class Branch
{
    public BranchSnapshot CaptureState() => new(Id, Version, Archived,
        Code,
        Name,
        Address,
        TypeId,
        Floors,
        Rules.Snapshot(ResponsibleUserIds),
        Rules.Snapshot(PhotoFileIds),
        Rules.Snapshot(DocumentFileIds),
        Parameters, OperationFrom, OperationTo, SchemaId, Fields);
    public static Branch Restore(BranchSnapshot state) => new(state);
    private Branch(BranchSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        Code = state.Code;
        Name = state.Name;
        Address = state.Address;
        TypeId = state.TypeId;
        Floors = state.Floors;
        ResponsibleUserIds = Rules.Snapshot(state.ResponsibleUserIds);
        PhotoFileIds = Rules.Snapshot(state.PhotoFileIds);
        DocumentFileIds = Rules.Snapshot(state.DocumentFileIds);
        Parameters = state.Parameters;
        OperationFrom = state.OperationFrom;
        OperationTo = state.OperationTo;
        SchemaId = state.SchemaId;
        if (state.Fields is not null) SetFields(state.Fields);
    }
}
