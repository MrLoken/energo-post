using Energo.Domain.Common;
using Energo.Domain.Modules.Access;
using Energo.Domain.Modules.Analytics;
using Energo.Domain.Modules.Automation;
using Energo.Domain.Modules.Calculation;
using Energo.Domain.Modules.Customization;
using Energo.Domain.Modules.Exchange;
using Energo.Domain.Modules.Maintenance;
using Energo.Domain.Modules.Metering;
using Energo.Domain.Modules.Registry;
namespace Energo.Domain.Modules.Maintenance;

/// <summary>Domain-owned state, independent of any storage format. Never bind this type from HTTP.</summary>
public sealed record NotificationSnapshot(Guid Id, long Version, bool Archived,
    Guid RecipientId,
    Guid RelatedEntityId,
    string Message,
    DateTimeOffset? ReadAt);

public sealed partial class Notification
{
    public NotificationSnapshot CaptureState() => new(Id, Version, Archived,
        RecipientId,
        RelatedEntityId,
        Message,
        ReadAt is null ? null : ReadAt);
    public static Notification Restore(NotificationSnapshot state) => new(state);
    private Notification(NotificationSnapshot state) : base(state.Id, state.Version, state.Archived)
    {
        RecipientId = state.RecipientId;
        RelatedEntityId = state.RelatedEntityId;
        Message = state.Message;
        ReadAt = state.ReadAt is null ? null : state.ReadAt;
    }
}
