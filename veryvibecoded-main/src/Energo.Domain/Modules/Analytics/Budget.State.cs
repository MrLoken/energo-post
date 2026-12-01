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
namespace Energo.Domain.Modules.Analytics;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record BudgetSnapshot(Guid Id, long Version, bool Archived,
    Guid BranchId,
    Guid ResourceId,
    Period Period,
    decimal AmountRubles);

public sealed partial class Budget
{
    public BudgetSnapshot CaptureState() => new(Id, Version, Archived,
        BranchId,
        ResourceId,
        Period,
        AmountRubles);
    public static Budget Restore(BudgetSnapshot state) => new(state);
    private Budget(BudgetSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        BranchId = state.BranchId;
        ResourceId = state.ResourceId;
        Period = state.Period;
        AmountRubles = state.AmountRubles;
    }
}
