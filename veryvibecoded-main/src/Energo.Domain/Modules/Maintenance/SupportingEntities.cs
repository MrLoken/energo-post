using Energo.Domain.Common;
namespace Energo.Domain.Modules.Maintenance;

public sealed partial class Contractor : AggregateRoot
{
    public string Name { get; private set; }
    public string Contact { get; private set; }
    public Contractor(Guid id, string name, string contact) : base(id) { Name = Rules.Text(name); Contact = Rules.Text(contact, 2000); }
    public void Update(string name, string contact, ChangeContext context)
    { EnsureChange(context); var n = Rules.Text(name); var c = Rules.Text(contact, 2000); Name = n; Contact = c; Changed("contractorUpdated", context); }
    public void Retire(bool hasUnfinishedAssignments, ChangeContext context)
    { EnsureChange(context); Rules.Require(!hasUnfinishedAssignments, "unfinishedWork", "Reassign unfinished work first."); Archive(context); }
}
public sealed partial class Notification : AggregateRoot
{
    public Guid RecipientId { get; }
    public Guid RelatedEntityId { get; }
    public string Message { get; }
    public DateTimeOffset? ReadAt { get; private set; }
    public Notification(Guid id, Guid recipientId, Guid relatedEntityId, string message) : base(id)
    { RecipientId = Rules.Id(recipientId); RelatedEntityId = Rules.Id(relatedEntityId); Message = Rules.Text(message, 4000); }
    public void MarkRead(ChangeContext context)
    {
        EnsureChange(context); Rules.Require(context.ActorId == RecipientId, "forbidden", "Only recipient can mark notification as read.");
        if (ReadAt is not null) return; ReadAt = context.At; Changed("notificationRead", context);
    }
}
