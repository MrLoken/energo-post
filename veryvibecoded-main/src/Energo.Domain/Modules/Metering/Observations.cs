using System.Collections.ObjectModel;
using Energo.Domain.Common;
using Energo.Domain.Modules.Customization;
namespace Energo.Domain.Modules.Metering;

public enum ObservationSource { Manual, Import, Integration, ConfirmedRecognition }
public enum ObservationState { Accepted, Estimated, Pending, Rejected, Superseded }
public sealed record ObservationRevision(int Number, decimal Value, DateTimeOffset MeasuredAt, ObservationSource Source, DateTimeOffset RegisteredAt,
    Guid AuthorId, string Reason, ObservationState State, int? Replaces, Guid? ConfirmedBy,
    Guid? Id = null, string? SourceReference = null, IReadOnlyList<Guid>? FileIds = null);

/// <summary>One logical observation at one register/instant. A pending correction does not replace the accepted revision.</summary>
public sealed partial class Reading : AggregateRoot
{
    private readonly List<ObservationRevision> _revisions = [];
    public Guid InstallationId { get; }
    public Guid RegisterId { get; }
    private readonly EffectivePeriod _installationPeriod;
    public DateTimeOffset MeasuredAt => Active?.MeasuredAt ?? _revisions[^1].MeasuredAt;
    public IReadOnlyList<ObservationRevision> Revisions => _revisions.AsReadOnly();
    public ObservationRevision? Active => _revisions.SingleOrDefault(x => x.State is ObservationState.Accepted or ObservationState.Estimated);
    public Reading(Guid id, Guid installationId, Guid registerId, DateTimeOffset measuredAt, EffectivePeriod installationPeriod,
        decimal value, ObservationSource source, Guid author, DateTimeOffset registeredAt, bool suspicious, bool estimated = false,
        string? sourceReference = null, IEnumerable<Guid>? fileIds = null) : base(id)
    {
        InstallationId = Rules.Id(installationId); RegisterId = Rules.Id(registerId); _installationPeriod = installationPeriod;
        Rules.Require(installationPeriod.Contains(measuredAt) || installationPeriod.To == measuredAt, "outsideInstallation", "Reading must be within installation, including its closing boundary.");
        Rules.Require(measuredAt <= registeredAt.AddMinutes(5), "futureReading", "Reading is too far in the future.");
        _revisions.Add(new(1, Rules.NonNegative(Rules.Decimal(value)), measuredAt.ToUniversalTime(), Rules.EnumValue(source), registeredAt.ToUniversalTime(), Rules.Id(author),
            "Initial observation", suspicious ? ObservationState.Pending : estimated ? ObservationState.Estimated : ObservationState.Accepted, null, null, id,
            sourceReference is null ? null : Rules.Text(sourceReference), Rules.Ids(fileIds ?? [])));
    }
    public void Correct(decimal value, ObservationSource source, bool suspicious, bool estimated, ChangeContext context)
        => CorrectAt(MeasuredAt, value, source, suspicious, estimated, context);
    public void CorrectAt(DateTimeOffset measuredAt, decimal value, ObservationSource source, bool suspicious, bool estimated,
        ChangeContext context, IEnumerable<Guid>? fileIds = null, int? targetRevision = null)
    {
        EnsureChange(context); Rules.NonNegative(Rules.Decimal(value)); Rules.EnumValue(source);
        Rules.Require(_installationPeriod.Contains(measuredAt) || _installationPeriod.To == measuredAt, "outsideInstallation", "Corrected reading must remain within its installation.");
        Rules.Require(measuredAt <= context.At.AddMinutes(5), "futureReading", "Reading is too far in the future.");
        var pending = _revisions.SingleOrDefault(r => r.State == ObservationState.Pending);
        var prior = pending ?? Active ?? _revisions[^1];
        Rules.Require(targetRevision is null || prior.Number == targetRevision, "invalidReadingRevision", "Correction must target the current revision.");
        var files = fileIds is null ? prior.FileIds : Rules.Ids(fileIds);
        if (pending is not null)
            _revisions[pending.Number - 1] = pending with { State = ObservationState.Superseded };
        if (!suspicious) SupersedeActive();
        _revisions.Add(new(_revisions.Count + 1, value, measuredAt.ToUniversalTime(), source, context.At, context.ActorId, context.Reason,
            suspicious ? ObservationState.Pending : estimated ? ObservationState.Estimated : ObservationState.Accepted,
            prior.Number, null, Guid.NewGuid(), prior.SourceReference, files));
        Changed("readingCorrected", context);
    }
    public void Confirm(bool estimated, bool physicallyValidChain, ChangeContext context)
    {
        EnsureChange(context); var pending = Pending();
        Rules.Require(pending.AuthorId != context.ActorId, "separationOfDuties", "Author cannot confirm own reading.");
        Rules.Require(physicallyValidChain, "invalidReadingChain", "Record reset/rollover or correct the reading first.");
        SupersedeActive(); _revisions[pending.Number - 1] = pending with { State = estimated ? ObservationState.Estimated : ObservationState.Accepted, ConfirmedBy = context.ActorId };
        Changed("readingConfirmed", context);
    }
    public void Reject(ChangeContext context)
    {
        EnsureChange(context); var pending = Pending();
        Rules.Require(pending.AuthorId != context.ActorId, "separationOfDuties", "Author cannot reject own reading.");
        _revisions[pending.Number - 1] = pending with { State = ObservationState.Rejected, ConfirmedBy = context.ActorId };
        Changed("readingRejected", context);
    }
    private ObservationRevision Pending() => _revisions.SingleOrDefault(r => r.State == ObservationState.Pending)
        ?? throw new DomainException("noPendingRevision", "No pending revision.");
    private void SupersedeActive()
    { if (Active is { } active) _revisions[active.Number - 1] = active with { State = ObservationState.Superseded }; }
}

public enum PrimarySource { CumulativeReadings, PeriodVolumes }
public enum PointPurpose { Independent, ControlSubmeter }
public sealed partial class MeteringPoint : AggregateRoot
{
    public string? Name { get; }
    public Guid? UnitId { get; }
    public IReadOnlyDictionary<Guid, FieldValue> Fields { get; } = new ReadOnlyDictionary<Guid, FieldValue>(new Dictionary<Guid, FieldValue>());
    public Guid ResourceId { get; }
    public Guid? ParentId { get; }
    public PointPurpose Purpose { get; }
    public IReadOnlyList<Guid> BranchIds { get; }
    public Timeline<PrimarySource> Source { get; private set; }
    public bool IncludedInNetworkTotal => Purpose == PointPurpose.Independent;
    public MeteringPoint(Guid id, Guid resourceId, Guid? parentId, PointPurpose purpose, IEnumerable<Guid> branches, EffectivePeriod period, PrimarySource source) : base(id)
    {
        ResourceId = Rules.Id(resourceId); ParentId = parentId is null ? null : Rules.Id(parentId.Value); Purpose = Rules.EnumValue(purpose);
        Rules.Require(parentId != id && (purpose != PointPurpose.ControlSubmeter || parentId is not null), "invalidPointParent", "Control submeter requires another parent point.");
        BranchIds = Rules.Ids(branches); Rules.Require(BranchIds.Count > 0, "missingRecipients", "Point must serve at least one branch.");
        Source = new(period, Rules.EnumValue(source));
    }
    public MeteringPoint(Guid id, Guid resourceId, Guid? parentId, PointPurpose purpose, IEnumerable<Guid> branches,
        EffectivePeriod period, PrimarySource source, string name, Guid unitId, IReadOnlyDictionary<Guid, FieldValue> fields)
        : this(id, resourceId, parentId, purpose, branches, period, source)
    {
        Name = Rules.Text(name, 500);
        UnitId = Rules.Id(unitId);
        Fields = new ReadOnlyDictionary<Guid, FieldValue>(fields.ToDictionary());
    }

    public void Retire(ChangeContext context) => Archive(context);

    public void ChangeSource(EffectivePeriod period, PrimarySource source, ChangeContext context)
    { EnsureChange(context); Source = Source.Replace(period, Rules.EnumValue(source), context.Reason); Changed("primarySourceChanged", context); }
}

public sealed record PeriodVolume
{
    public Guid Id { get; }
    public Guid PointId { get; }
    public Period Period { get; }
    public decimal Quantity { get; }
    public Guid UnitId { get; }
    public bool Estimated { get; }
    public PeriodVolume(Guid id, Guid pointId, Period period, decimal quantity, Guid unitId, bool estimated)
    { Id = Rules.Id(id); PointId = Rules.Id(pointId); Period = period; Quantity = Rules.NonNegative(Rules.Decimal(quantity)); UnitId = Rules.Id(unitId); Estimated = estimated; }
    public static void EnsureNoOverlap(IEnumerable<PeriodVolume> activeVolumes)
    {
        foreach (var group in activeVolumes.GroupBy(x => x.PointId))
        {
            var sorted = group.OrderBy(x => x.Period.From).ToArray();
            for (var i = 1; i < sorted.Length; i++) Rules.Require(!sorted[i - 1].Period.Overlaps(sorted[i].Period), "overlappingVolumes", "Primary volumes overlap.");
        }
    }
}
