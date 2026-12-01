using Energo.Domain.Common;
namespace Energo.Domain.Modules.Metering;

public sealed record VolumeExternalId(string Source, string Value);
public enum PeriodObservationKind { ResourceVolume, Visitors }
public sealed record PeriodObservationRevision(int Number, Period Period, decimal Value, ObservationSource Source,
    ObservationState State, Guid AuthorId, DateTimeOffset RegisteredAt, string Reason, int? Replaces, Guid? ConfirmedBy,
    Guid? Id = null, Guid? UnitId = null, string? Zone = null, bool? Estimated = null, IReadOnlyList<Guid>? FileIds = null, IReadOnlyList<VolumeExternalId>? ExternalIds = null);
/// <summary>Revisioned direct volume or attendance. The owner is a metering point or branch respectively.</summary>
public sealed partial class PeriodObservation : AggregateRoot
{
    public Guid OwnerId { get; }
    public Guid UnitId { get; }
    public PeriodObservationKind Kind { get; }
    private readonly List<PeriodObservationRevision> _revisions = [];
    public IReadOnlyList<PeriodObservationRevision> Revisions => _revisions.AsReadOnly();
    public PeriodObservationRevision? Active => _revisions.SingleOrDefault(r => r.State is ObservationState.Accepted or ObservationState.Estimated);
    public PeriodObservation(Guid id, Guid ownerId, Guid unitId, PeriodObservationKind kind, Period period, decimal value,
        ObservationSource source, bool suspicious, bool estimated, Guid authorId, DateTimeOffset registeredAt,
        string? zone = null, IEnumerable<Guid>? fileIds = null, IEnumerable<VolumeExternalId>? externalIds = null) : base(id)
    {
        OwnerId = Rules.Id(ownerId); UnitId = Rules.Id(unitId); Kind = Rules.EnumValue(kind); Validate(period, value, registeredAt);
        _revisions.Add(new(1, period, value, Rules.EnumValue(source), suspicious ? ObservationState.Pending : estimated ? ObservationState.Estimated : ObservationState.Accepted,
            Rules.Id(authorId), registeredAt.ToUniversalTime(), "Initial observation", null, null, id, UnitId,
            zone is null ? null : Rules.Text(zone), estimated, Rules.Ids(fileIds ?? []), Rules.Snapshot(externalIds ?? [])));
    }
    public void Correct(Period period, decimal value, ObservationSource source, bool suspicious, bool estimated, ChangeContext context,
        Guid? unitId = null, string? zone = null, IEnumerable<Guid>? fileIds = null, int? targetRevision = null, IEnumerable<VolumeExternalId>? externalIds = null)
    {
        EnsureChange(context); Validate(period, value, context.At); Rules.EnumValue(source);
        var pending = _revisions.SingleOrDefault(x => x.State == ObservationState.Pending);
        var prior = pending ?? Active ?? _revisions[^1];
        Rules.Require(targetRevision is null || targetRevision == prior.Number, "invalidVolumeRevision",
            "Correction must target the current revision.");
        var targetUnit = unitId is { } unit ? Rules.Id(unit) : prior.UnitId ?? UnitId;
        var targetZone = zone is null ? prior.Zone : Rules.Text(zone);
        var files = fileIds is null ? prior.FileIds : Rules.Ids(fileIds);
        if (pending is not null) _revisions[pending.Number - 1] = pending with { State = ObservationState.Superseded };
        if (!suspicious) Supersede();
        _revisions.Add(new(_revisions.Count + 1, period, value, source,
            suspicious ? ObservationState.Pending : estimated ? ObservationState.Estimated : ObservationState.Accepted,
            context.ActorId, context.At, context.Reason, prior.Number, null, Guid.NewGuid(), targetUnit, targetZone, estimated, files,
            externalIds is null ? prior.ExternalIds : Rules.Snapshot(externalIds)));
        Changed("periodObservationCorrected", context);
    }
    public void Confirm(bool estimated, ChangeContext context)
    {
        EnsureChange(context); var pending = Pending(); Rules.Require(pending.AuthorId != context.ActorId, "separationOfDuties", "Author cannot confirm own observation.");
        Supersede(); _revisions[pending.Number - 1] = pending with { State = estimated ? ObservationState.Estimated : ObservationState.Accepted, ConfirmedBy = context.ActorId };
        Changed("periodObservationConfirmed", context);
    }
    public void Reject(ChangeContext context)
    {
        EnsureChange(context);
        var pending = Pending();
        Rules.Require(pending.AuthorId != context.ActorId, "separationOfDuties", "Author cannot reject own observation.");
        _revisions[pending.Number - 1] = pending with { State = ObservationState.Rejected, ConfirmedBy = context.ActorId };
        Changed("periodObservationRejected", context);
    }
    private PeriodObservationRevision Pending() => _revisions.SingleOrDefault(r => r.State == ObservationState.Pending) ?? throw new DomainException("noPendingRevision", "No pending revision.");
    private void Supersede() { if (Active is { } active) _revisions[active.Number - 1] = active with { State = ObservationState.Superseded }; }
    private void Validate(Period period, decimal value, DateTimeOffset registeredAt)
    {
        Rules.NonNegative(Rules.Decimal(value)); Rules.Require(period.To <= registeredAt.AddMinutes(5), "futureObservation", "Observed interval cannot end in the future.");
        Rules.Require(Kind != PeriodObservationKind.Visitors || decimal.Truncate(value) == value, "fractionalVisitors", "Visitor count must be an integer.");
    }
    public static void EnsureNoOverlap(IEnumerable<PeriodObservation> primaryObservations)
    {
        foreach (var group in primaryObservations.Where(o => o.Active is not null).GroupBy(o => (o.OwnerId, o.Kind, o.Active!.Zone ?? "total")))
        {
            var rows = group.Select(o => o.Active!).OrderBy(r => r.Period.From).ToArray();
            for (var i = 1; i < rows.Length; i++) Rules.Require(!rows[i - 1].Period.Overlaps(rows[i].Period), "overlappingObservations", "Accepted primary intervals must not overlap.");
        }
    }
}
