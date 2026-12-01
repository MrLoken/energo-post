using Energo.Domain.Common;

namespace Energo.Application.Modules.Metering;

public sealed record ReadingIncreaseThreshold(Guid ResourceId, string Zone, Guid UnitId, decimal Limit);

public sealed class PublishedReadingThresholds
{
    private readonly Dictionary<(Guid ResourceId, string Zone, Guid UnitId), decimal> limits = [];

    public PublishedReadingThresholds(IEnumerable<ReadingIncreaseThreshold> published)
    {
        foreach (var threshold in published)
        {
            var key = (Rules.Id(threshold.ResourceId), Rules.Text(threshold.Zone, 50), Rules.Id(threshold.UnitId));
            var limit = Rules.NonNegative(Rules.Decimal(threshold.Limit));
            Rules.Require(limits.TryAdd(key, limit), "duplicateReadingThreshold",
                "Only one published reading threshold is allowed for each resource, zone and register unit.");
        }
    }

    public bool IsEmpty => limits.Count == 0;

    public decimal? Find(Guid resourceId, string zone, Guid unitId) =>
        limits.TryGetValue((resourceId, zone, unitId), out var limit) ? limit : null;
}
