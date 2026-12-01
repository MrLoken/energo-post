using Energo.Domain.Common;
using Energo.Domain.Modules.Access;

namespace Energo.Domain.Modules.Analytics;

public enum AnomalyRuleKind { Spike, PeerDeviation, MissingData, VerificationOverdue, BudgetExceeded }

public sealed record AnomalyRuleSettings
{
    public string Name { get; }
    public AnomalyRuleKind Kind { get; }
    public Guid? ResourceId { get; }
    public AccessScope Scope { get; }
    public decimal Threshold { get; }
    public int MinimumHistoryPeriods { get; }
    public bool Enabled { get; }

    public AnomalyRuleSettings(string name, AnomalyRuleKind kind, Guid? resourceId, AccessScope scope,
        decimal threshold, int minimumHistoryPeriods, bool enabled)
    {
        Name = Rules.Text(name, 500);
        Kind = Rules.EnumValue(kind);
        ResourceId = resourceId is { } id ? Rules.Id(id) : null;
        Scope = scope;
        Threshold = Rules.NonNegative(Rules.Decimal(threshold));
        Rules.Require(kind switch
        {
            AnomalyRuleKind.Spike or AnomalyRuleKind.PeerDeviation => threshold > 1,
            AnomalyRuleKind.MissingData => threshold > 0 && decimal.Truncate(threshold) == threshold,
            AnomalyRuleKind.VerificationOverdue => threshold == 0,
            AnomalyRuleKind.BudgetExceeded => threshold >= 1,
            _ => false
        }, "invalidAnomalyThreshold", "The threshold is outside the range allowed for this anomaly rule.");
        Rules.Require(minimumHistoryPeriods is >= 1 and <= 120, "invalidHistoryPeriods", "History must be between 1 and 120 periods.");
        MinimumHistoryPeriods = minimumHistoryPeriods;
        Enabled = enabled;
    }
}

public sealed class AnomalyRule : AggregateRoot
{
    public AnomalyRuleSettings Settings { get; private set; }

    public AnomalyRule(Guid id, AnomalyRuleSettings settings) : base(id) => Settings = settings;

    private AnomalyRule(Guid id, long version, bool archived, AnomalyRuleSettings settings) : base(id, version, archived) =>
        Settings = settings;

    public static AnomalyRule Restore(Guid id, long version, bool archived, AnomalyRuleSettings settings) =>
        new(id, version, archived, settings);

    public void Update(AnomalyRuleSettings settings, ChangeContext context)
    {
        EnsureChange(context);
        Settings = settings;
        Changed("anomalyRuleUpdated", context);
    }

    public void Retire(ChangeContext context) => Archive(context);
}
