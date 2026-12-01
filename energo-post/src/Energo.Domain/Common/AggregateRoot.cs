namespace Energo.Domain.Common;

public sealed record ChangeContext
{
    public Guid ActorId { get; }
    public DateTimeOffset At { get; }
    public long ExpectedVersion { get; }
    public string Reason { get; }
    public ChangeContext(Guid actorId, DateTimeOffset at, long expectedVersion, string reason)
    {
        ActorId = Rules.Id(actorId); At = at.ToUniversalTime();
        Rules.Require(expectedVersion > 0, "invalidVersion", "Version must be positive.");
        ExpectedVersion = expectedVersion; Reason = Rules.Text(reason, 2000);
    }
}

public sealed record AggregateChanged(Guid EventId, DateTimeOffset OccurredAt, Guid AggregateId,
    string AggregateType, long Version, Guid ActorId, string Action, string Reason) : DomainEvent(EventId, OccurredAt);

public abstract class AggregateRoot
{
    private readonly List<DomainEvent> _events = [];
    protected AggregateRoot(Guid id) { Id = Rules.Id(id); }
    protected AggregateRoot(Guid id, long version, bool archived) : this(id)
    {
        Rules.Require(version > 0, "invalidVersion", "Restored version must be positive.");
        Version = version; Archived = archived;
    }
    public Guid Id { get; }
    public long Version { get; private set; } = 1;
    public bool Archived { get; private set; }
    public IReadOnlyList<DomainEvent> Events => _events.AsReadOnly();
    public void ClearEvents() => _events.Clear();
    protected void EnsureChange(ChangeContext context)
    {
        Rules.Require(context.ExpectedVersion == Version, "versionConflict", "Aggregate has changed.");
        Rules.Require(!Archived, "archived", "Archived aggregate cannot be changed.");
    }
    protected void Changed(string action, ChangeContext context)
    {
        Version = checked(Version + 1);
        _events.Add(new AggregateChanged(Guid.NewGuid(), context.At, Id, GetType().Name, Version, context.ActorId, action, context.Reason));
    }
    protected void Archive(ChangeContext context, string action = "archived") { EnsureChange(context); Archived = true; Changed(action, context); }
}
