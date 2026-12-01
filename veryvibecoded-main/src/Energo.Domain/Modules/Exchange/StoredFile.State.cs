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
namespace Energo.Domain.Modules.Exchange;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record StoredFileSnapshot(Guid Id, long Version, bool Archived,
    Guid OwnerId,
    Guid BranchId,
    string Name,
    string MediaType,
    long Length,
    FileState State,
    string? RejectionReason);

public sealed partial class StoredFile
{
    public StoredFileSnapshot CaptureState() => new(Id, Version, Archived,
        OwnerId,
        BranchId,
        Name,
        MediaType,
        Length,
        State,
        RejectionReason is null ? null : RejectionReason);
    public static StoredFile Restore(StoredFileSnapshot state) => new(state);
    private StoredFile(StoredFileSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        OwnerId = state.OwnerId;
        BranchId = state.BranchId;
        Name = state.Name;
        MediaType = state.MediaType;
        Length = state.Length;
        State = state.State;
        RejectionReason = state.RejectionReason is null ? null : state.RejectionReason;
    }
}
