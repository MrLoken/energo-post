using Energo.Domain.Common;
namespace Energo.Domain.Modules.Analytics;

public enum ForecastMethod { LinearTrend, SeasonalNaive }
public sealed record MonthlyObservation(DateOnly Month, decimal Quantity);
public sealed record ForecastPoint(DateOnly Month, decimal Expected, decimal Lower, decimal Upper);
public sealed record ForecastResult(Guid SourceSnapshotId, ForecastMethod Method, IReadOnlyList<ForecastPoint> Points, string UncertaintyMethod);
public static class Forecasting
{
    public static ForecastResult Calculate(Guid sourceSnapshotId, ForecastMethod method, IReadOnlyList<MonthlyObservation> history, int horizon)
    {
        Rules.Id(sourceSnapshotId); Rules.EnumValue(method); Rules.Require(horizon is >= 1 and <= 24, "invalidHorizon", "Forecast horizon must be 1..24 months.");
        Rules.Require(history.Count >= (method == ForecastMethod.SeasonalNaive ? 24 : 6), "insufficientHistory", "Not enough complete monthly observations for the requested method.");
        for (var i = 0; i < history.Count; i++)
        {
            Rules.NonNegative(history[i].Quantity);
            Rules.Require(history[i].Month.Day == 1 && (i == 0 || history[i].Month == history[i - 1].Month.AddMonths(1)), "invalidMonthlyHistory", "Monthly observations must be contiguous, ordered and unique.");
        }
        var n = history.Count; var meanX = (n - 1) / 2m; var meanY = history.Average(x => x.Quantity);
        decimal numerator = 0, denominator = 0;
        for (var i = 0; i < n; i++) { numerator += (i - meanX) * (history[i].Quantity - meanY); denominator += (i - meanX) * (i - meanX); }
        var slope = numerator / denominator; var intercept = meanY - slope * meanX;
        var residuals = method == ForecastMethod.LinearTrend
            ? history.Select((v, i) => Math.Abs(v.Quantity - (intercept + slope * i))).ToArray()
            : history.Skip(12).Select((v, i) => Math.Abs(v.Quantity - history[i].Quantity)).ToArray();
        var spread = residuals.Average() * 2; List<ForecastPoint> points = [];
        for (var h = 0; h < horizon; h++)
        {
            var predicted = method == ForecastMethod.LinearTrend ? intercept + slope * (n + h) : history[n - 12 + h % 12].Quantity;
            predicted = Math.Max(0, predicted);
            points.Add(new(history[^1].Month.AddMonths(h + 1), predicted, Math.Max(0, predicted - spread), predicted + spread));
        }
        return new(sourceSnapshotId, method, points.AsReadOnly(), "Heuristic range: ±2 mean absolute residuals; not a calibrated confidence interval.");
    }
}
public sealed record ScenarioResult(Guid BaselineSnapshotId, decimal BaselineCost, decimal ScenarioCost, decimal Difference);
public static class ScenarioModel
{
    public static ScenarioResult Evaluate(Guid baselineSnapshotId, decimal quantity, decimal unitPrice, decimal consumptionChangeFraction, decimal priceChangeFraction)
    {
        Rules.Id(baselineSnapshotId); Rules.NonNegative(quantity); Rules.NonNegative(unitPrice);
        Rules.Require(consumptionChangeFraction >= -1 && priceChangeFraction >= -1, "invalidScenario", "Scenario cannot produce negative quantity or price.");
        var baseline = quantity * unitPrice; var scenario = quantity * (1 + consumptionChangeFraction) * unitPrice * (1 + priceChangeFraction);
        return new(baselineSnapshotId, baseline, scenario, scenario - baseline);
    }
}
