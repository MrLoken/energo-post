using Energo.Domain.Common;
using Energo.Domain.Modules.Calculation;
namespace Energo.Domain.Modules.Analytics;

public enum AnomalyVerdict { Detected, NotDetected, InsufficientData }
public sealed record AnomalyEvaluation(AnomalyVerdict Verdict, decimal? Baseline, string Reason);
public static class AnomalyRules
{
    public static AnomalyEvaluation ConsumptionSpike(decimal current, IReadOnlyList<decimal> completeMonthlyHistory, decimal coverage,
        decimal factor = 1.5m, int minimumHistoryPeriods = 3)
    {
        Rules.NonNegative(current); Rules.Fraction(coverage); Rules.Require(factor > 1, "invalidThreshold", "Spike factor must exceed one.");
        Rules.Require(minimumHistoryPeriods is >= 1 and <= 120, "invalidHistoryPeriods", "Spike history must be between 1 and 120 months.");
        foreach (var value in completeMonthlyHistory) Rules.NonNegative(value);
        if (completeMonthlyHistory.Count < minimumHistoryPeriods || coverage < .9m)
            return new(AnomalyVerdict.InsufficientData, null, $"Requires {minimumHistoryPeriods} comparable complete months and 90% coverage.");
        var baseline = Median(completeMonthlyHistory.TakeLast(minimumHistoryPeriods));
        return Compare(current, baseline, factor, "Compared to the median daily rate of comparable complete months.");
    }
    public static AnomalyEvaluation PeerDeviation(decimal intensity, IReadOnlyList<decimal> otherComparableBranches, decimal factor = 1.5m)
    {
        Rules.NonNegative(intensity); Rules.Require(factor > 1, "invalidThreshold", "Factor must exceed one.");
        foreach (var value in otherComparableBranches) Rules.NonNegative(value);
        if (otherComparableBranches.Count < 5) return new(AnomalyVerdict.InsufficientData, null, "Requires five other comparable branches.");
        return Compare(intensity, Median(otherComparableBranches), factor, "Compared to peer median.");
    }

    private static AnomalyEvaluation Compare(decimal current, decimal median, decimal factor, string reason)
    {
        if (median == 0 && current > 0)
            return new(AnomalyVerdict.Detected, 0, "Consumption is positive and the comparison median is zero.");
        var detected = median <= decimal.MaxValue / factor && current > median * factor;
        return new(detected ? AnomalyVerdict.Detected : AnomalyVerdict.NotDetected, median, reason);
    }

    private static decimal Median(IEnumerable<decimal> values)
    {
        var sorted = values.Order().ToArray();
        var middle = sorted.Length / 2;
        if (sorted.Length % 2 != 0) return sorted[middle];
        var lower = sorted[middle - 1];
        return lower + (sorted[middle] - lower) / 2;
    }
    public static bool MissingReading(DateTimeOffset? lastReading, DateTimeOffset now, int thresholdDays = 35)
    { Rules.Require(thresholdDays > 0, "invalidThreshold", "Threshold must be positive."); return lastReading is null || now - lastReading > TimeSpan.FromDays(thresholdDays); }
    public static bool VerificationOverdue(DateOnly validUntil, DateOnly today) => today > validUntil;
    public static bool BudgetExceeded(decimal cost, decimal budget) => Rules.NonNegative(cost) > Rules.NonNegative(budget);
}
public sealed record SavingEstimate
{
    public decimal MinimumRubles { get; }
    public decimal MaximumRubles { get; }
    public decimal? InvestmentRubles { get; }
    public Period Period { get; }
    public string Formula { get; }
    public IReadOnlyList<string> Assumptions { get; }
    public Metric PaybackPeriods => InvestmentRubles is { } investment ? Metrics.Ratio(investment, MinimumRubles) : new(null, "missingData");
    public SavingEstimate(decimal minimumRubles, decimal maximumRubles, decimal? investmentRubles, Period period, string formula, IEnumerable<string> assumptions)
    {
        MinimumRubles = Rules.NonNegative(Rules.Decimal(minimumRubles)); MaximumRubles = Rules.NonNegative(Rules.Decimal(maximumRubles));
        Rules.Require(maximumRubles >= minimumRubles, "invalidRange", "Maximum saving is below minimum.");
        InvestmentRubles = investmentRubles is { } i ? Rules.NonNegative(Rules.Decimal(i)) : null; Period = period; Formula = Rules.Text(formula, 4000);
        Assumptions = Rules.Snapshot(assumptions.Select(a => Rules.Text(a, 2000)));
    }
    public static decimal Lighting(int count, decimal oldWatts, decimal newWatts, decimal hours, decimal price)
    {
        Rules.Require(count > 0 && oldWatts >= newWatts, "invalidLighting", "Lighting replacement must reduce power.");
        Rules.NonNegative(newWatts); Rules.NonNegative(hours); Rules.NonNegative(price);
        return count * (oldWatts - newWatts) / 1000 * hours * price;
    }
    public static decimal Excess(decimal actual, decimal baseline, decimal price)
    { Rules.NonNegative(actual); Rules.NonNegative(baseline); Rules.NonNegative(price); return Math.Max(0, actual - baseline) * price; }
}
public enum RecommendationState { New, Accepted, Dismissed }
public sealed partial class Recommendation : AggregateRoot
{
    public Guid BranchId { get; }
    public Guid CalculationSnapshotId { get; }
    public string Explanation { get; }
    public SavingEstimate Estimate { get; }
    public IReadOnlyList<Guid> EvidenceIds { get; }
    public string? ExclusionGroup { get; }
    public RecommendationState State { get; private set; }
    public Recommendation(Guid id, Guid branchId, Guid calculationSnapshotId, string explanation, SavingEstimate estimate, IEnumerable<Guid> evidenceIds, string? exclusionGroup = null) : base(id)
    {
        BranchId = Rules.Id(branchId); CalculationSnapshotId = Rules.Id(calculationSnapshotId); Explanation = Rules.Text(explanation, 10000); Estimate = estimate;
        EvidenceIds = Rules.Ids(evidenceIds); Rules.Require(EvidenceIds.Count > 0, "missingEvidence", "Recommendation requires source evidence.");
        ExclusionGroup = exclusionGroup is null ? null : Rules.Text(exclusionGroup);
    }
    public void Accept(ChangeContext context)
    { EnsureChange(context); Rules.Require(State == RecommendationState.New, "invalidState", "Recommendation has already been resolved."); State = RecommendationState.Accepted; Changed("recommendationAccepted", context); }
    public void Dismiss(ChangeContext context)
    { EnsureChange(context); Rules.Require(State == RecommendationState.New, "invalidState", "Recommendation has already been resolved."); State = RecommendationState.Dismissed; Changed("recommendationDismissed", context); }
    public static decimal SumMinimumSavings(IEnumerable<Recommendation> recommendations)
    {
        var list = recommendations.ToArray();
        Rules.Require(list.Select(r => r.Id).Distinct().Count() == list.Length && !list.Where(r => r.ExclusionGroup is not null).GroupBy(r => (r.BranchId, r.ExclusionGroup)).Any(g => g.Count() > 1), "mutuallyExclusiveMeasures", "Do not sum duplicate or mutually exclusive measures.");
        Rules.Require(list.Select(r => r.Estimate.Period).Distinct().Count() <= 1, "incomparablePeriods", "Savings require the same assessment period.");
        return list.Sum(r => r.Estimate.MinimumRubles);
    }
}
public enum InitiativeState { Planned, InProgress, Completed, Cancelled }
public sealed record SavingAssessment(Guid SnapshotId, Period Baseline, Period ResultPeriod, decimal EstimatedActualSaving, string ComparabilityLimitations);
public sealed partial class SavingInitiative : AggregateRoot
{
    public Guid RecommendationId { get; }
    public SavingEstimate Expected { get; }
    public InitiativeState State { get; private set; }
    public decimal? ActualInvestment { get; private set; }
    public SavingAssessment? Assessment { get; private set; }
    public SavingInitiative(Guid id, Guid recommendationId, SavingEstimate expected) : base(id) { RecommendationId = Rules.Id(recommendationId); Expected = expected; }
    public void Start(ChangeContext context)
    { EnsureChange(context); Rules.Require(State == InitiativeState.Planned, "invalidState", "Start planned initiative only."); State = InitiativeState.InProgress; Changed("initiativeStarted", context); }
    public void Complete(decimal actualInvestment, ChangeContext context)
    { EnsureChange(context); Rules.Require(State == InitiativeState.InProgress, "invalidState", "Complete in-progress initiative only."); ActualInvestment = Rules.NonNegative(Rules.Decimal(actualInvestment)); State = InitiativeState.Completed; Changed("initiativeCompleted", context); }
    public void Assess(SavingAssessment assessment, ChangeContext context)
    {
        EnsureChange(context); Rules.Require(State == InitiativeState.Completed, "invalidState", "Assess completed initiative only."); Rules.Id(assessment.SnapshotId); Rules.Text(assessment.ComparabilityLimitations, 4000);
        Rules.Require(!assessment.Baseline.Overlaps(assessment.ResultPeriod), "overlappingAssessment", "Baseline and result periods must not overlap.");
        Assessment = assessment; Changed("initiativeAssessed", context);
    }
    public void Cancel(ChangeContext context)
    { EnsureChange(context); Rules.Require(State is InitiativeState.Planned or InitiativeState.InProgress, "invalidState", "Terminal initiative cannot be cancelled."); State = InitiativeState.Cancelled; Changed("initiativeCancelled", context); }
}
