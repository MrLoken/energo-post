using Energo.Domain.Common;

namespace Energo.Domain.Modules.Registry;

public sealed record AttendanceExternalId(string Source, string Value);
public sealed record AttendanceRevision(OccupancyObservation Observation, Guid Author, DateTimeOffset CreatedAt,
    string? Reason, IReadOnlyList<AttendanceExternalId> ExternalIds);

public sealed class Attendance : AggregateRoot
{
    private readonly List<AttendanceRevision> revisions;
    public Guid BranchId => Current.Observation.BranchId;
    public IReadOnlyList<AttendanceRevision> Revisions => revisions.AsReadOnly();
    public AttendanceRevision Current => revisions[^1];

    public Attendance(Guid id, Guid branchId, Period period, int visitors, string source, bool estimated,
        Guid author, DateTimeOffset at, IReadOnlyList<AttendanceExternalId> externalIds) : base(id)
    {
        revisions = [Build(id, branchId, period, visitors, source, estimated, author, at, null, externalIds)];
    }

    private Attendance(Guid id, long version, bool archived, IEnumerable<AttendanceRevision> history) : base(id, version, archived)
    { revisions = history.ToList(); }

    public static Attendance Restore(Guid id, long version, bool archived, IEnumerable<AttendanceRevision> history) =>
        new(id, version, archived, history);

    public void Correct(Period period, int visitors, string source, bool estimated,
        IReadOnlyList<AttendanceExternalId> externalIds, ChangeContext context)
    {
        EnsureChange(context);
        revisions.Add(Build(Guid.NewGuid(), BranchId, period, visitors, source, estimated, context.ActorId,
            context.At, context.Reason, externalIds));
        Changed("occupancyCorrected", context);
    }

    private static AttendanceRevision Build(Guid id, Guid branchId, Period period, int visitors, string source, bool estimated,
        Guid author, DateTimeOffset at, string? reason, IReadOnlyList<AttendanceExternalId> externalIds)
    {
        Rules.Require(period.To <= at, "futureObservation", "Attendance must describe a completed period.");
        Rules.Require(source is "manual" or "import" or "integration", "invalidSource", "Unknown attendance source.");
        return new(new(id, branchId, period, visitors, source, estimated), Rules.Id(author), at,
            reason, Rules.Snapshot(externalIds));
    }
}
