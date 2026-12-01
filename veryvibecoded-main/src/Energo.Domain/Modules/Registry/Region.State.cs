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
public sealed record RegionSnapshot(Guid Id, long Version, bool Archived,
    string Code,
    string Name);

public sealed partial class Region
{
    public RegionSnapshot CaptureState() => new(Id, Version, Archived,
        Code,
        Name);
    public static Region Restore(RegionSnapshot state) => new(state);
    private Region(RegionSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        Code = state.Code;
        Name = state.Name;
    }
}
