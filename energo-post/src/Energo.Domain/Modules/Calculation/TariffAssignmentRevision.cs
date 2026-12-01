using Energo.Domain.Common;

namespace Energo.Domain.Modules.Calculation;

public sealed record TariffAssignmentSnapshot(TariffAssignment Assignment, long Version, bool Archived, string Reason, Guid? SupersedesId);

public sealed class TariffAssignmentRevision : AggregateRoot
{
    public TariffAssignment Assignment { get; }
    public string Reason { get; }
    public Guid? SupersedesId { get; }

    public TariffAssignmentRevision(TariffAssignment assignment, string reason, Guid? supersedesId = null) : base(assignment.Id)
    {
        Assignment = assignment;
        Reason = Rules.Text(reason, 500);
        SupersedesId = supersedesId is { } previous ? Rules.Id(previous) : null;
    }

    private TariffAssignmentRevision(TariffAssignmentSnapshot snapshot)
        : base(snapshot.Assignment.Id, snapshot.Version, snapshot.Archived)
    {
        Assignment = snapshot.Assignment;
        Reason = snapshot.Reason;
        SupersedesId = snapshot.SupersedesId;
    }

    public TariffAssignmentSnapshot CaptureState() => new(Assignment, Version, Archived, Reason, SupersedesId);
    public static TariffAssignmentRevision Restore(TariffAssignmentSnapshot snapshot) => new(snapshot);

    public void Retire(ChangeContext change) => Archive(change);

    public IReadOnlyList<TariffAssignmentRevision> Correct(EffectivePeriod replacement, ChangeContext context)
    {
        EnsureChange(context);
        Rules.Require(Assignment.Period.Contains(replacement), "invalidAssignmentPeriod",
            "The correction must be inside the prior assignment period.");
        var fragments = new List<TariffAssignmentRevision>();
        if (Assignment.Period.From < replacement.From)
            fragments.Add(Fragment(new EffectivePeriod(Assignment.Period.From, replacement.From)));
        if (replacement.To is { } end && (Assignment.Period.To is null || end < Assignment.Period.To))
            fragments.Add(Fragment(new EffectivePeriod(end, Assignment.Period.To)));
        Archive(context, "tariffAssignmentCorrected");
        return fragments;
    }

    private TariffAssignmentRevision Fragment(EffectivePeriod period) =>
        new(new(Guid.NewGuid(), Assignment.PointId, Assignment.TariffId, Assignment.ResourceId, Assignment.Zone, period), Reason, Id);
}
