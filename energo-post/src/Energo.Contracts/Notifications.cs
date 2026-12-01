namespace Energo.Contracts;

public sealed record NotificationResponse(Guid Id, string Version, string Title, string Body, string TargetType, Guid TargetId, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);
