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
public sealed record RecognitionDraftSnapshot(Guid Id, long Version, bool Archived,
    Guid FileId,
    IReadOnlyDictionary<string, RecognizedField> Fields,
    IReadOnlyDictionary<string, string>? ConfirmedValues,
    Guid? ConfirmedBy);

public sealed partial class RecognitionDraft
{
    public RecognitionDraftSnapshot CaptureState() => new(Id, Version, Archived,
        FileId,
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, RecognizedField>(Fields.ToDictionary()),
        ConfirmedValues is null ? null : new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(ConfirmedValues.ToDictionary()),
        ConfirmedBy is null ? null : ConfirmedBy);
    public static RecognitionDraft Restore(RecognitionDraftSnapshot state) => new(state);
    private RecognitionDraft(RecognitionDraftSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        FileId = state.FileId;
        Fields = new System.Collections.ObjectModel.ReadOnlyDictionary<string, RecognizedField>(state.Fields.ToDictionary());
        ConfirmedValues = state.ConfirmedValues is null ? null : new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(state.ConfirmedValues.ToDictionary());
        ConfirmedBy = state.ConfirmedBy is null ? null : state.ConfirmedBy;
    }
}
