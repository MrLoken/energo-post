namespace Energo.Domain.Common;

public sealed record Period
{
    public DateTimeOffset From { get; }
    public DateTimeOffset To { get; }
    public long Ticks => (To - From).Ticks;
    public Period(DateTimeOffset from, DateTimeOffset to)
    {
        Rules.Require(from < to, "invalidPeriod", "Period must be nonempty [from,to).");
        From = from.ToUniversalTime(); To = to.ToUniversalTime();
    }
    public bool Contains(DateTimeOffset at) => From <= at && at < To;
    public bool Contains(Period other) => From <= other.From && other.To <= To;
    public bool Overlaps(Period other) => From < other.To && other.From < To;
    public Period? Intersect(Period other)
    {
        var from = From > other.From ? From : other.From; var to = To < other.To ? To : other.To;
        return from < to ? new(from, to) : null;
    }
}

public sealed record EffectivePeriod
{
    public DateTimeOffset From { get; }
    public DateTimeOffset? To { get; }
    public EffectivePeriod(DateTimeOffset from, DateTimeOffset? to)
    {
        Rules.Require(to is null || from < to, "invalidPeriod", "Effective period must be nonempty.");
        From = from.ToUniversalTime(); To = to?.ToUniversalTime();
    }
    public bool Contains(DateTimeOffset at) => From <= at && (To is null || at < To);
    public bool Contains(EffectivePeriod other) => From <= other.From && (To is null || other.To is not null && other.To <= To);
    public bool Overlaps(EffectivePeriod other) => (To is null || other.From < To) && (other.To is null || From < other.To);
}

public sealed record EffectiveValue<T>(EffectivePeriod Period, T Value);
public sealed record TimelineRevision<T>(IReadOnlyList<EffectiveValue<T>> Entries, string Reason);

/// <summary>Immutable timeline; corrections return a new value and preserve the complete previous snapshot.</summary>
public sealed class Timeline<T> where T : notnull
{
    public IReadOnlyList<EffectiveValue<T>> Entries { get; }
    public IReadOnlyList<TimelineRevision<T>> History { get; }
    public Timeline(EffectivePeriod period, T value) : this([new(period, value)], []) { }
    private Timeline(IEnumerable<EffectiveValue<T>> entries, IEnumerable<TimelineRevision<T>> history)
    { Entries = Rules.Snapshot(entries); History = Rules.Snapshot(history); }
    public static Timeline<T> Restore(IEnumerable<EffectiveValue<T>> entries, IEnumerable<TimelineRevision<T>> history)
    {
        var values = entries.ToArray();
        static void Validate(IReadOnlyList<EffectiveValue<T>> items)
        {
            Rules.Require(items.Count > 0, "invalidTimeline", "Timeline cannot be empty.");
            for (var i = 1; i < items.Count; i++)
                Rules.Require(items[i - 1].Period.To == items[i].Period.From, "invalidTimeline", "Timeline must be contiguous and ordered.");
        }
        Validate(values);
        var revisions = history.Select(h => new TimelineRevision<T>(Rules.Snapshot(h.Entries), Rules.Text(h.Reason, 2000))).ToArray();
        foreach (var revision in revisions) Validate(revision.Entries);
        return new(values, revisions);
    }
    public T At(DateTimeOffset at) => Entries.SingleOrDefault(e => e.Period.Contains(at)) is { } found ? found.Value
        : throw new DomainException("missingHistoricalValue", "No historical value at requested instant.");
    public Timeline<T> Replace(EffectivePeriod period, T value, string reason)
    {
        Rules.Text(reason, 2000);
        var total = new EffectivePeriod(Entries[0].Period.From, Entries[^1].Period.To);
        Rules.Require(total.Contains(period), "historyOutsideLifetime", "Correction must be inside the timeline lifetime.");
        List<EffectiveValue<T>> next = [];
        foreach (var entry in Entries)
        {
            if (!entry.Period.Overlaps(period)) { next.Add(entry); continue; }
            if (entry.Period.From < period.From) next.Add(new(new(entry.Period.From, period.From), entry.Value));
            if (period.To is { } end && (entry.Period.To is null || end < entry.Period.To)) next.Add(new(new(end, entry.Period.To), entry.Value));
        }
        next.Add(new(period, value));
        return new(next.OrderBy(e => e.Period.From), History.Append(new(Entries, reason)));
    }
}
