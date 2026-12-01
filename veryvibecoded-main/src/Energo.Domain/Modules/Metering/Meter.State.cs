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
public sealed record MeterSnapshot(Guid Id, long Version, bool Archived,
    string SerialNumber,
    Guid ResourceId,
    IReadOnlyList<RegisterDefinition> Registers,
    IReadOnlyList<Verification> Verifications, string? Manufacturer = null, string? Model = null,
    DateOnly? InitialVerificationDueOn = null, IReadOnlyList<Guid>? FileIds = null);

public sealed partial class Meter
{
    public MeterSnapshot CaptureState() => new(Id, Version, Archived,
        SerialNumber,
        ResourceId,
        Rules.Snapshot(Registers),
        Rules.Snapshot(_verifications), Manufacturer, Model, InitialVerificationDueOn, FileIds);
    public static Meter Restore(MeterSnapshot state) => new(state);
    private Meter(MeterSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        SerialNumber = state.SerialNumber;
        ResourceId = state.ResourceId;
        Registers = Rules.Snapshot(state.Registers);
        _verifications.AddRange(state.Verifications);
        Manufacturer = state.Manufacturer;
        Model = state.Model;
        InitialVerificationDueOn = state.InitialVerificationDueOn;
        FileIds = Rules.Snapshot(state.FileIds ?? []);
    }
}
