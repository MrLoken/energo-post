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
public sealed record ImportBatchSnapshot(Guid Id, long Version, bool Archived,
    Guid FileId,
    ImportState State,
    long? PreviewInputVersion,
    Guid? PreviewId,
    IReadOnlyList<ImportRow> Rows,
    IReadOnlyList<int> CommittedRows);

public sealed partial class ImportBatch
{
    public ImportBatchSnapshot CaptureState() => new(Id, Version, Archived,
        FileId,
        State,
        PreviewInputVersion is null ? null : PreviewInputVersion,
        PreviewId is null ? null : PreviewId,
        Rules.Snapshot(Rows),
        Rules.Snapshot(CommittedRows));
    public static ImportBatch Restore(ImportBatchSnapshot state) => new(state);
    private ImportBatch(ImportBatchSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        FileId = state.FileId;
        State = state.State;
        PreviewInputVersion = state.PreviewInputVersion is null ? null : state.PreviewInputVersion;
        PreviewId = state.PreviewId is null ? null : state.PreviewId;
        Rows = Rules.Snapshot(state.Rows);
        CommittedRows = Rules.Snapshot(state.CommittedRows);
    }
}
