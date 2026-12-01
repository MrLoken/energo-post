namespace Energo.Contracts;
public sealed record AnalyticsQueryRequest(Guid[]? BranchIds,Guid? RegionId,Guid[]? ResourceIds,
    VolumePeriodRequest? Period,string? Granularity,string? GroupBy,VolumePeriodRequest? ComparisonPeriod,bool IncludeEstimated);
