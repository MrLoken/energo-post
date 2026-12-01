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
namespace Energo.Domain.Modules.Calculation;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record TariffSnapshot(Guid Id, long Version, bool Archived,
    string Name,
    IReadOnlyList<TariffRate> Rates,
    bool Published);

public sealed partial class Tariff
{
    public TariffSnapshot CaptureState() => new(Id, Version, Archived,
        Name,
        Rules.Snapshot(Rates),
        Published);
    public static Tariff Restore(TariffSnapshot state) => new(state);
    private Tariff(TariffSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        Name = state.Name;
        Rates = Rules.Snapshot(state.Rates);
        Published = state.Published;
    }
}
