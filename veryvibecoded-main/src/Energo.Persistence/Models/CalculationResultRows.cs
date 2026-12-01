namespace Energo.Persistence.Models;

public sealed class CalculationRunRow
{
    public Guid Id { get; set; }
    public Guid[] BranchIds { get; set; } = [];
    public Guid? IntegrationTokenId { get; set; }
    public Guid? TargetPointId { get; set; }
    public string[]? TargetZones { get; set; }
    public DateTimeOffset From { get; set; }
    public DateTimeOffset To { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public long DirectorySequence { get; set; }
    public long? PublicationSequence { get; set; }
    public string? InputVersion { get; set; }
    public string? AnalysisJson { get; set; }
    public List<CalculationInputReferenceData> Inputs { get; set; } = [];
    public List<ConsumptionCoverageData> Coverage { get; set; } = [];
}

public sealed record CalculationInputReferenceData(string Type, Guid Id, long? Version, Guid? RevisionId);
public sealed record ConsumptionCoverageData(Guid PointId, Guid ResourceId, Guid[] BranchIds, string Zone,
    long ExpectedTicks, long CoveredTicks, long TariffTicks, decimal EstimatedVolume, decimal Volume, long EstimatedTicks,
    string[] Reasons);

public sealed class ConsumptionLineRow
{
    public Guid Id { get; set; }
    public Guid RunId { get; set; }
    public Guid PointId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RegionId { get; set; }
    public Guid ResourceId { get; set; }
    public Guid UnitId { get; set; }
    public string Zone { get; set; } = "";
    public DateTimeOffset From { get; set; }
    public DateTimeOffset To { get; set; }
    public decimal Volume { get; set; }
    public decimal? Net { get; set; }
    public decimal? Vat { get; set; }
    public Guid? TariffId { get; set; }
    public Guid? AllocationRuleId { get; set; }
    public Guid[] ObservationIds { get; set; } = [];
    public decimal EstimatedShare { get; set; }
    public bool IncludedInTotals { get; set; }
}
