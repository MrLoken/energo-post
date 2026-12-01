using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Registry;

namespace Energo.Application.Modules.Calculation;

public sealed record ConsumptionFilters(DirectoryFilters Directory, DateTimeOffset? From, DateTimeOffset? To,
    string? InputVersion, Guid? PointId, Guid? ResourceId);
public sealed record PublishedConsumptionLine(Guid Id, Guid PointId, Guid BranchId, Guid ResourceId, Guid UnitId, string Zone,
    DateTimeOffset From, DateTimeOffset To, decimal Volume, decimal? Net, decimal? Vat, Guid? TariffId, Guid? AllocationRuleId,
    Guid[] ObservationIds, decimal EstimatedShare, string InputVersion, DateTimeOffset PublishedAt, string State);

public interface IPublishedConsumptionStore
{
    Task<long> HighWaterAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<PublishedConsumptionLine>> ListAsync(ConsumptionFilters filters, BranchSecurity permissions, long water,
        DirectoryPosition? after, DateTimeOffset at, CancellationToken cancellationToken);
}

public sealed class PublishedConsumption(IPublishedConsumptionStore store, IBranchStore snapshots, ICurrentActor actor,
    ScopedRoleAccess scope, IClock clock, DirectoryCursor cursor)
{
    public Task<DirectoryPage<PublishedConsumptionLine>> ListAsync(ConsumptionFilters filters, string? token,
        CancellationToken cancellationToken) => snapshots.ReadSnapshotAsync(async () =>
    {
        var at = CalculationRuns.Timestamp(clock.UtcNow);
        var grants = await scope.AuthorizeAsync("calculation.read", _ => true, cancellationToken);
        var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            directory = "consumptionLines", actorId = actor.UserId, filters, grants.Version
        })));
        var current = token is null ? null : cursor.Read(token, binding, at);
        var water = current?.HighWater ?? await store.HighWaterAsync(cancellationToken);
        var lines = await store.ListAsync(filters, grants, water, current?.After, at, cancellationToken);
        var limit = filters.Directory.Limit;
        var next = lines.Count > limit
            ? cursor.Write(water, new(lines[limit - 1].PublishedAt, lines[limit - 1].Id), current?.ExpiresAt ?? at.AddDays(1), binding)
            : null;
        return new DirectoryPage<PublishedConsumptionLine>(lines.Take(limit).ToArray(), next);
    }, cancellationToken);
}
