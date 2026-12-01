using Energo.Domain.Common;
namespace Energo.Domain.Modules.Metering;

public static class MeteringTopology
{
    /// <summary>Application supplies the complete affected ancestry, including nodes outside an interactive page.</summary>
    public static void Validate(IEnumerable<MeteringPoint> points, IReadOnlySet<Guid> explicitlyDisjointIndependentChildren)
    {
        var list = points.ToArray(); Rules.Require(list.Select(p => p.Id).Distinct().Count() == list.Length, "duplicatePoint", "Point IDs must be unique.");
        var byId = list.ToDictionary(p => p.Id);
        foreach (var point in list)
        {
            var visited = new HashSet<Guid> { point.Id }; var current = point;
            while (current.ParentId is { } parentId)
            {
                Rules.Require(visited.Add(parentId), "cyclicMeteringTree", "Metering ancestry contains a cycle.");
                Rules.Require(byId.ContainsKey(parentId), "missingParentPoint", "Supply the complete ancestry.");
                var parent = byId[parentId];
                ValidateParent(current, parent, explicitlyDisjointIndependentChildren.Contains(current.Id));
                current = parent;
            }
        }
    }
    public static void ValidateParent(MeteringPoint child, MeteringPoint parent, bool disjointCoverage)
    {
        Rules.Require(child.ParentId == parent.Id, "missingParentPoint", "The parent does not match the child.");
        Rules.Require(parent.ResourceId == child.ResourceId, "parentResourceMismatch", "Parent and child must measure the same resource.");
        Rules.Require(child.Purpose != PointPurpose.Independent || disjointCoverage, "doubleCountingRisk", "Independent child requires explicitly disjoint physical coverage.");
    }

    public static void EnsureRegistersBelongToSingleInstallation(IEnumerable<Installation> installations)
    {
        var owners = new HashSet<Guid>();
        foreach (var installation in installations) foreach (var register in installation.InitialValues.Keys)
            Rules.Require(owners.Add(register), "registerAlreadyInstalled", "Register identity belongs to exactly one installation; replacement creates new registers.");
    }
    public static void ValidateReading(Reading reading, Installation installation)
    {
        Rules.Require(reading.InstallationId == installation.Id && installation.InitialValues.ContainsKey(reading.RegisterId), "foreignRegister", "Reading must reference an installed register.");
        foreach (var revision in reading.Revisions.Where(r => r.State is ObservationState.Accepted or ObservationState.Estimated or ObservationState.Pending))
            Rules.Require(installation.Period.Contains(revision.MeasuredAt) || installation.Period.To == revision.MeasuredAt, "outsideInstallation", "Active/pending reading is outside the current installation period.");
    }
    public static void EnsureUniqueAcceptedReadings(IEnumerable<Reading> readings)
    {
        var active = readings.Where(r => r.Active is not null).ToArray();
        Rules.Require(active.Select(r => (r.RegisterId, r.MeasuredAt)).Distinct().Count() == active.Length, "duplicateReading", "Only one accepted observation is allowed per register and instant.");
    }
}
