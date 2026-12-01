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
namespace Energo.Domain.Modules.Customization;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record ResourceDefinitionSnapshot(Guid Id, long Version, bool Archived,
    string Code,
    string DisplayName,
    Unit BaseUnit);

public sealed partial class ResourceDefinition
{
    public ResourceDefinitionSnapshot CaptureState() => new(Id, Version, Archived,
        Code,
        DisplayName,
        BaseUnit);
    public static ResourceDefinition Restore(ResourceDefinitionSnapshot state) => new(state);
    private ResourceDefinition(ResourceDefinitionSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        Code = state.Code;
        DisplayName = state.DisplayName;
        BaseUnit = state.BaseUnit;
    }
}
