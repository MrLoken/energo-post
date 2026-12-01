using Energo.Domain.Common;
namespace Energo.Domain.Modules.Calculation;

public sealed partial class Tariff : AggregateRoot
{
    public string Name { get; }
    public IReadOnlyList<TariffRate> Rates { get; }
    public bool Published { get; private set; }
    public Tariff(Guid id, string name, IEnumerable<TariffRate> rates, bool published = false) : base(id)
    {
        Name = Rules.Text(name); Rates = Rules.Snapshot(rates); Published = published;
        Rules.Require(Rates.Count > 0 && Rates.Select(r => (r.ResourceId, r.UnitId, r.Zone)).Distinct().Count() == Rates.Count, "invalidTariffRates", "Tariff rates must be nonempty and unique per resource, unit and zone.");
    }
    public void Publish(ChangeContext context)
    { EnsureChange(context); Rules.Require(!Published, "alreadyPublished", "Tariff is already published."); Published = true; Changed("tariffPublished", context); }
    public void Retire(ChangeContext context) => Archive(context);
}
public sealed record TariffAssignment
{
    public Guid Id { get; }
    public Guid PointId { get; }
    public Guid TariffId { get; }
    public Guid ResourceId { get; }
    public string Zone { get; }
    public EffectivePeriod Period { get; }
    public TariffAssignment(Guid id, Guid pointId, Guid tariffId, Guid resourceId, string zone, EffectivePeriod period)
    { Id = Rules.Id(id); PointId = Rules.Id(pointId); TariffId = Rules.Id(tariffId); ResourceId = Rules.Id(resourceId); Zone = Rules.Text(zone, 500); Period = period; }
    public static void EnsureNoOverlap(IEnumerable<TariffAssignment> assignments)
    {
        foreach (var group in assignments.GroupBy(a => (a.PointId, a.ResourceId, a.Zone)))
        {
            var sorted = group.OrderBy(a => a.Period.From).ToArray();
            for (var i = 1; i < sorted.Length; i++) Rules.Require(!sorted[i - 1].Period.Overlaps(sorted[i].Period), "overlappingTariffs", "Assignments cannot overlap for a point/resource/zone.");
        }
    }
}
