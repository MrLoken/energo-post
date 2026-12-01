using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Domain.Modules.Access;

namespace Energo.Application.Modules.Customization;

public sealed class CustomizationAccess(ICurrentAccessReader access, IRoleAdministrationStore locations,
    IntegrationTokens integration, ICurrentActor actor, IClock clock, DirectoryCursor cursor)
{
    internal async Task<DirectoryPage<T>> ListAsync<T>(string directory, DirectoryFilters filters, string? token,
        Func<Task<long>> readHighWater, Func<long, DirectoryPosition?, Task<IReadOnlyList<T>>> read,
        Func<T, DirectoryPosition> position, CancellationToken cancellationToken)
    {
        var authorization = await AuthorizeAsync(false, cancellationToken);
        var now = ReadTime();
        var selected = await MatchesFiltersAsync(filters, authorization.Scopes, now, cancellationToken);
        var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            directory, actor = ActorId(), filters, authorization.Version, selected
        })));
        var current = token is null ? null : cursor.Read(token, binding, now);
        if (!selected) return new DirectoryPage<T>([], null);
        var highWater = current?.HighWater ?? await readHighWater();
        var items = await read(highWater, current?.After);
        var next = items.Count > filters.Limit
            ? cursor.Write(highWater, position(items[filters.Limit - 1]), current?.ExpiresAt ?? now.AddDays(1), binding)
            : null;
        return new DirectoryPage<T>(items.Take(filters.Limit).ToArray(), next);
    }

    internal DateTimeOffset ReadTime()
    {
        var now = clock.UtcNow;
        return now.AddTicks(-(now.Ticks % 10));
    }

    internal async Task<(AccessScope[] Scopes, string Version)> AuthorizeAsync(bool write, CancellationToken cancellationToken)
    {
        var id = ActorId();
        if (actor.IntegrationTokenId is { } tokenId)
        {
            var token = await integration.AuthorizeAsync(tokenId, id, write ? "customization.write" : "customization.read",
                role => !write || role == Role.Administrator, cancellationToken);
            if (token is null || write && token.Scope.Kind != ScopeKind.Network)
                throw new AccessCommandException("permissionDenied", "The token does not grant customization access.");
            return ([token.Scope], token.Id.ToString("D"));
        }

        if (await access.FindUserAsync(id, cancellationToken) is null)
            throw new AccessCommandException("unauthenticated", "Authentication required.");
        var assignments = (await access.ListAssignmentsAsync(id, cancellationToken)).Where(x => !x.Archived)
            .OrderBy(x => x.Id).ToArray();
        if (write && !assignments.Any(x => x.Role == Role.Administrator && x.Scope.Kind == ScopeKind.Network))
            throw new AccessCommandException("permissionDenied", "Network administrator access is required.");
        return (assignments.Select(x => x.Scope).ToArray(),
            JsonSerializer.Serialize(assignments.Select(x => new { x.Id, x.Version })));
    }

    private async Task<bool> MatchesFiltersAsync(DirectoryFilters filters, AccessScope[] scopes, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (filters.BranchId is { } branch)
        {
            var located = await locations.LocateBranchesAsync([branch], now, false, cancellationToken);
            return located.Count == 1 && (filters.RegionId is null || located[0].RegionId == filters.RegionId)
                && scopes.Any(g => g.Covers(located[0]));
        }
        if (filters.RegionId is not { } region) return true;
        if (!await locations.IsActiveRegionAsync(region, cancellationToken)) return false;
        if (scopes.Any(x => x.Kind == ScopeKind.Network || x.Kind == ScopeKind.Region && x.RegionId == region)) return true;
        var branchIds = scopes.SelectMany(x => x.BranchIds).Distinct().ToArray();
        return branchIds.Length > 0 && (await locations.LocateBranchesAsync(branchIds, now, false, cancellationToken))
            .Any(x => x.RegionId == region);
    }

    internal Guid ActorId() => actor.IsAuthenticated && actor.UserId is { } id
        ? id : throw new AccessCommandException("unauthenticated", "Authentication required.");

}
