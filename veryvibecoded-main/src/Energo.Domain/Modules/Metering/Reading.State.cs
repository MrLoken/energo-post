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
public sealed record ReadingSnapshot(Guid Id, long Version, bool Archived,
    Guid InstallationId,
    Guid RegisterId,
    EffectivePeriod InstallationPeriod,
    IReadOnlyList<ObservationRevision> Revisions);

public sealed partial class Reading
{
    public ReadingSnapshot CaptureState() => new(Id, Version, Archived,
        InstallationId,
        RegisterId,
        _installationPeriod,
        Rules.Snapshot(_revisions));
    public static Reading Restore(ReadingSnapshot state) => new(state);
    private Reading(ReadingSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        InstallationId = state.InstallationId;
        RegisterId = state.RegisterId;
        _installationPeriod = state.InstallationPeriod;
        _revisions.AddRange(state.Revisions);
    }
}
