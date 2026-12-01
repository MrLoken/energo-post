using Energo.Application.Modules.Access;
using Energo.Domain.Common;

namespace Energo.Application.Modules.Registry;

public sealed record SpaceHistoryView(Guid Id, long Version, DateTimeOffset From, DateTimeOffset? To, decimal Area,
    string Reason, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public interface ISpaceHistoryStore
{
    Task<long> HighWaterAsync(Guid spaceId, CancellationToken cancellationToken);
    Task<IReadOnlyList<SpaceHistoryView>> ListAsync(Guid spaceId, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, CancellationToken cancellationToken);
    void StageInitial(Guid spaceId, EffectivePeriod period, decimal area, DateTimeOffset at);
    Task<SpaceHistoryView> ReplaceAsync(Guid spaceId, EffectivePeriod period, decimal area, string reason,
        DateTimeOffset at, CancellationToken cancellationToken);
    Task<SpaceHistoryView> ExecuteAsync(Guid actorId, Guid spaceId, AccessCommandKey key, DateTimeOffset now,
        Func<Task> authorize, Func<Task<SpaceHistoryView>> command, CancellationToken cancellationToken);
}
