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
public sealed record BackgroundJobSnapshot(Guid Id, long Version, bool Archived,
    Guid SubjectId,
    JobState State,
    int Progress,
    bool CanCancel,
    Guid? ResultId,
    string? ErrorCode);

public sealed partial class BackgroundJob
{
    public BackgroundJobSnapshot CaptureState() => new(Id, Version, Archived,
        SubjectId,
        State,
        Progress,
        CanCancel,
        ResultId is null ? null : ResultId,
        ErrorCode is null ? null : ErrorCode);
    public static BackgroundJob Restore(BackgroundJobSnapshot state) => new(state);
    private BackgroundJob(BackgroundJobSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        SubjectId = state.SubjectId;
        State = state.State;
        Progress = state.Progress;
        CanCancel = state.CanCancel;
        ResultId = state.ResultId is null ? null : state.ResultId;
        ErrorCode = state.ErrorCode is null ? null : state.ErrorCode;
    }
}
