using Energo.Application.Modules.Access;
using Energo.Domain.Common;
using Energo.Domain.Modules.Registry;

namespace Energo.Application.Modules.Registry;

public sealed record BranchHistoryView(Guid Id, long Version, DateTimeOffset From, DateTimeOffset? To, Guid RegionId,
    decimal Area, string Timezone, OpeningInterval[] Weekly, ScheduleException[] Exceptions, string Reason,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool Archived);

public interface IBranchHistoryStore
{
    Task<long> HighWaterAsync(Guid branchId, CancellationToken cancellationToken);
    Task<IReadOnlyList<BranchHistoryView>> ListAsync(Guid branchId, DirectoryFilters filters, long highWater,
        DirectoryPosition? after, CancellationToken cancellationToken);
    void StageInitial(Guid branchId, EffectivePeriod period, BranchParameters parameters, DateTimeOffset at);
    Task<BranchHistoryView> ReplaceAsync(Guid branchId, EffectivePeriod period, BranchParameters parameters, string reason,
        DateTimeOffset at, CancellationToken cancellationToken);
    Task<BranchHistoryView> ExecuteAsync(Guid actorId, Guid branchId, AccessCommandKey key, DateTimeOffset now,
        Func<Task> authorize, Func<Task<BranchHistoryView>> command, CancellationToken cancellationToken);
}
