using Energo.Domain.Common;
namespace Energo.Domain.Modules.Registry;

public sealed record OccupancyObservation
{
    public Guid Id { get; }
    public Guid BranchId { get; }
    public Period Period { get; }
    public long Visitors { get; }
    public string Source { get; }
    public bool Estimated { get; }
    public OccupancyObservation(Guid id, Guid branchId, Period period, long visitors, string source, bool estimated)
    { Id = Rules.Id(id); BranchId = Rules.Id(branchId); Period = period; Rules.Require(visitors >= 0, "negativeVisitors", "Visitors cannot be negative."); Visitors = visitors; Source = Rules.Text(source); Estimated = estimated; }
    public static void EnsureNoOverlap(IEnumerable<OccupancyObservation> primaryObservations)
    {
        foreach (var group in primaryObservations.GroupBy(o => o.BranchId))
        {
            var sorted = group.OrderBy(o => o.Period.From).ToArray();
            for (var i = 1; i < sorted.Length; i++) Rules.Require(!sorted[i - 1].Period.Overlaps(sorted[i].Period), "overlappingOccupancy", "Primary attendance observations cannot overlap.");
        }
    }
}
public sealed record EquipmentMarker
{
    public Guid EquipmentId { get; }
    public int Page { get; }
    public decimal X { get; }
    public decimal Y { get; }
    public EquipmentMarker(Guid equipmentId, int page, decimal x, decimal y)
    { EquipmentId = Rules.Id(equipmentId); Rules.Require(page >= 1, "invalidPage", "Page numbering starts at one."); Page = page; X = Rules.Fraction(x); Y = Rules.Fraction(y); }
}
public sealed partial class FloorPlan : AggregateRoot
{
    public Guid BranchId { get; }
    public Guid FileId { get; }
    public IReadOnlyList<EquipmentMarker> Markers { get; private set; } = [];
    public FloorPlan(Guid id, Guid branchId, Guid fileId) : base(id) { BranchId = Rules.Id(branchId); FileId = Rules.Id(fileId); }
    public void Place(IEnumerable<EquipmentMarker> markers, ChangeContext context)
    {
        EnsureChange(context); var candidate = Rules.Snapshot(markers);
        Rules.Require(candidate.Select(m => m.EquipmentId).Distinct().Count() == candidate.Count, "duplicateMarker", "Equipment can be placed once per plan.");
        Markers = candidate; Changed("floorPlanUpdated", context);
    }
}
public sealed partial class Region : AggregateRoot
{
    public string Code { get; }
    public string Name { get; private set; }
    public Region(Guid id, string code, string name) : base(id) { Code = Rules.Text(code, 50); Name = Rules.Text(name); }
    public void Rename(string name, ChangeContext context) { EnsureChange(context); Name = Rules.Text(name); Changed("regionRenamed", context); }
    public void Retire(bool hasActiveBranches, ChangeContext context)
    { EnsureChange(context); Rules.Require(!hasActiveBranches, "regionInUse", "Move or close active branches first."); Archive(context); }
}
