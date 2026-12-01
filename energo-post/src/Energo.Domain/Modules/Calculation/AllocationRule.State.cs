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
public sealed record AllocationRuleSnapshot(Guid Id, long Version, bool Archived,
    Guid PointId,
    EffectivePeriod Period,
    AllocationMethod Method,
    IReadOnlyList<AllocationRecipient> Recipients,
    bool Published, string Reason = "Initial allocation", Guid? SupersedesId = null);

public sealed partial class AllocationRule
{
    public AllocationRuleSnapshot CaptureState() => new(Id, Version, Archived,
        PointId,
        Period,
        Method,
        Rules.Snapshot(Recipients),
        Published, Reason, SupersedesId);
    public static AllocationRule Restore(AllocationRuleSnapshot state) => new(state);
    private AllocationRule(AllocationRuleSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        PointId = state.PointId;
        Period = state.Period;
        Method = state.Method;
        Recipients = Rules.Snapshot(state.Recipients);
        Published = state.Published;
        Reason = state.Reason;
        SupersedesId = state.SupersedesId;
    }
}
