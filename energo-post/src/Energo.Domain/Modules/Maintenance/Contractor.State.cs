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
namespace Energo.Domain.Modules.Maintenance;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record ContractorSnapshot(Guid Id, long Version, bool Archived,
    string Name,
    string Contact);

public sealed partial class Contractor
{
    public ContractorSnapshot CaptureState() => new(Id, Version, Archived,
        Name,
        Contact);
    public static Contractor Restore(ContractorSnapshot state) => new(state);
    private Contractor(ContractorSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        Name = state.Name;
        Contact = state.Contact;
    }
}
