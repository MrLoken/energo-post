using Energo.Domain.Common;
namespace Energo.Domain.Modules.Analytics;

public enum AnomalyState { Open, Acknowledged, Resolved }
public enum AnomalySeverity { Info, Warning, Critical }
public sealed record AnomalyMetric(decimal? Value, string Unit, string? Reason, decimal Coverage, decimal EstimatedShare,
    string[] MissingReasons, string InputVersion, string AlgorithmVersion, DateTimeOffset CalculatedAt);

public sealed record AnomalyEvidence(Guid RuleId, Guid RunId, Guid ResourceId, Period Period, AnomalySeverity Severity, AnomalyMetric Metric);

public sealed partial class Anomaly : AggregateRoot
{
    public Guid BranchId { get; }
    public Guid? SnapshotId { get; }
    public string RuleCode { get; }
    public AnomalyEvaluation Evaluation { get; }
    public AnomalyEvidence? Evidence { get; }
    public AnomalyState State { get; private set; }
    public Anomaly(Guid id, Guid branchId, Guid snapshotId, string ruleCode, AnomalyEvaluation evaluation) : base(id)
    {
        BranchId = Rules.Id(branchId); SnapshotId = Rules.Id(snapshotId); RuleCode = Rules.Text(ruleCode, 100);
        Rules.Require(evaluation.Verdict == AnomalyVerdict.Detected, "notAnAnomaly", "Only a detected result creates an anomaly."); Evaluation = evaluation;
    }
    public static Anomaly FromPublishedCalculation(Guid id, Guid branchId, Guid ruleId, Guid runId, Guid resourceId,
        Period period, string ruleCode, AnomalyEvaluation evaluation, AnomalyMetric metric) =>
        new(id, branchId, ruleCode, evaluation,
            new(Rules.Id(ruleId), Rules.Id(runId), Rules.Id(resourceId), period, AnomalySeverity.Warning, metric));

    private Anomaly(Guid id, Guid branchId, string ruleCode, AnomalyEvaluation evaluation, AnomalyEvidence evidence) : base(id)
    {
        BranchId = Rules.Id(branchId);
        RuleCode = Rules.Text(ruleCode, 100);
        Rules.Require(evaluation.Verdict == AnomalyVerdict.Detected, "notAnAnomaly", "Only a detected result creates an anomaly.");
        Rules.Text(evaluation.Reason, 500);
        Rules.Text(evidence.Metric.Unit, 40);
        Rules.Text(evidence.Metric.InputVersion, 64);
        Rules.Text(evidence.Metric.AlgorithmVersion, 500);
        Rules.Fraction(evidence.Metric.Coverage);
        Rules.Fraction(evidence.Metric.EstimatedShare);
        Evaluation = evaluation;
        Evidence = evidence;
    }
    public void Acknowledge(ChangeContext context)
    { EnsureChange(context); Rules.Require(State == AnomalyState.Open, "invalidState", "Only open anomaly can be acknowledged."); State = AnomalyState.Acknowledged; Changed("anomalyAcknowledged", context); }
    public void Resolve(ChangeContext context)
    { EnsureChange(context); RequireOpen(); State = AnomalyState.Resolved; Changed("anomalyResolved", context); }
    private void RequireOpen() => Rules.Require(State is AnomalyState.Open or AnomalyState.Acknowledged, "invalidState", "Anomaly is already closed.");
}
public sealed partial class Budget : AggregateRoot
{
    public Guid BranchId { get; }
    public Guid ResourceId { get; }
    public Period Period { get; }
    public decimal AmountRubles { get; private set; }
    public Budget(Guid id, Guid branchId, Guid resourceId, Period period, decimal amountRubles) : base(id)
    { BranchId = Rules.Id(branchId); ResourceId = Rules.Id(resourceId); Period = period; AmountRubles = Rules.NonNegative(Rules.Decimal(amountRubles)); }
    public void Revise(decimal amountRubles, ChangeContext context)
    { EnsureChange(context); AmountRubles = Rules.NonNegative(Rules.Decimal(amountRubles)); Changed("budgetRevised", context); }
}
