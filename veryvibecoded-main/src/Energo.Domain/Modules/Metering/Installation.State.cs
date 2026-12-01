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
public sealed record InstallationSnapshot(Guid Id, long Version, bool Archived,
    Guid MeterId,
    Guid PointId,
    EffectivePeriod Period,
    Timeline<decimal> Coefficient,
    IReadOnlyDictionary<Guid, decimal> InitialValues,
    IReadOnlyDictionary<Guid, decimal>? FinalValues,
    IReadOnlyList<RegisterEvent> RegisterEvents, IReadOnlyList<RegisterDefinition>? Registers = null);

public sealed partial class Installation
{
    public InstallationSnapshot CaptureState() => new(Id, Version, Archived,
        MeterId,
        PointId,
        Period,
        Coefficient,
        new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, decimal>(InitialValues.ToDictionary()),
        FinalValues is null ? null : new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, decimal>(FinalValues.ToDictionary()),
        Rules.Snapshot(_registerEvents), Registers);
    public static Installation Restore(InstallationSnapshot state) => new(state);
    private Installation(InstallationSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        MeterId = state.MeterId;
        PointId = state.PointId;
        Period = state.Period;
        Coefficient = state.Coefficient;
        InitialValues = new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, decimal>(state.InitialValues.ToDictionary());
        FinalValues = state.FinalValues is null ? null : new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, decimal>(state.FinalValues.ToDictionary());
        _registerEvents.AddRange(state.RegisterEvents);
        Registers = Rules.Snapshot(state.Registers ?? []);
    }
}
