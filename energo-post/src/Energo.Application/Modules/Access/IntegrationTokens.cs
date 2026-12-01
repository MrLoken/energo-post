using System.Security.Cryptography;
using System.Text;
using Energo.Application.Abstractions;
using Energo.Domain.Modules.Access;

namespace Energo.Application.Modules.Access;

public sealed record IntegrationToken(Guid Id, Guid SubjectId, Guid IssuerId, string Name, string[] Permissions,
    AccessScope Scope, DateTimeOffset IssuedAt, DateTimeOffset ExpiresAt, DateTimeOffset? RevokedAt);
public sealed record IssuedIntegrationToken(Guid Id, string Token, DateTimeOffset ExpiresAt);

public interface IIntegrationTokenStore
{
    Task<IntegrationToken?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<IntegrationToken?> FindByHashAsync(byte[] hash, CancellationToken cancellationToken);
    Task<bool> IsActiveAsync(Guid userId, bool service, CancellationToken cancellationToken);
    Task AddAsync(IntegrationToken token, byte[] hash, CancellationToken cancellationToken);
    Task RevokeAsync(IntegrationToken token, Guid actorId, DateTimeOffset now, string reason, CancellationToken cancellationToken);
    Task<IssuedIntegrationToken> ExecuteIssueAsync(Guid actorId, AccessCommandKey key, DateTimeOffset now, Func<Task> authorize,
        Func<Task<IssuedIntegrationToken>> issue, CancellationToken cancellationToken);
    Task ExecuteRevokeAsync(Guid actorId, Guid id, AccessCommandKey key, DateTimeOffset now, Func<Task> authorize,
        Func<Task> revoke, CancellationToken cancellationToken);
}

public sealed class IntegrationTokens(IIntegrationTokenStore tokens, IRoleAdministrationStore scopes,
    ICurrentAccessReader access, ICurrentActor actor, IClock clock)
{
    public const string Prefix = "energo_it_";

    public Task<IssuedIntegrationToken> IssueAsync(Guid subjectId, string name, string[] permissions, AccessScope scope,
        DateTimeOffset expiresAt, AccessCommandKey key, CancellationToken cancellationToken)
    {
        var issuerId = HumanActor();
        var now = Timestamp(clock.UtcNow);
        var expiry = Timestamp(expiresAt);
        var ordered = permissions.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        return tokens.ExecuteIssueAsync(issuerId, key, now, () => RequireAdministratorAsync(issuerId, scope, now, cancellationToken), async () =>
        {
            if (expiry <= now || expiry > now.AddDays(90))
                throw new AccessCommandException("invalidTokenLifetime", "A token must expire within the next 90 days.");
            await RequireActiveScopeAsync(scope, now, cancellationToken);
            if (!await tokens.IsActiveAsync(subjectId, true, cancellationToken))
                throw new AccessCommandException("resourceNotFound", "Active service user not found.");
            var issuerRoles = await access.ListAssignmentsAsync(issuerId, cancellationToken);
            var subjectRoles = await access.ListAssignmentsAsync(subjectId, cancellationToken);
            foreach (var permission in ordered)
            {
                if (permission.StartsWith("access.", StringComparison.Ordinal)
                    || !await CoveredAsync(ForPermission(issuerRoles, permission), scope, now, cancellationToken)
                    || !await CoveredAsync(ForPermission(subjectRoles, permission), scope, now, cancellationToken))
                    throw new AccessCommandException("permissionDenied", "The requested token rights exceed the available grants.");
            }

            var id = Guid.NewGuid();
            var secret = Prefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            await tokens.AddAsync(new(id, subjectId, issuerId, name, ordered, scope, now, expiry, null), Hash(secret), cancellationToken);
            return new(id, secret, expiry);
        }, cancellationToken);
    }

    public Task RevokeAsync(Guid id, string reason, AccessCommandKey key, CancellationToken cancellationToken)
    {
        var actorId = HumanActor();
        var now = Timestamp(clock.UtcNow);
        IntegrationToken? target = null;
        return tokens.ExecuteRevokeAsync(actorId, id, key, now, async () =>
        {
            var assignments = await scopes.AdministratorScopesAsync(actorId, cancellationToken);
            if (assignments.Count == 0)
                throw new AccessCommandException("permissionDenied", "Administrator access is required.");
            target = await tokens.FindAsync(id, cancellationToken);
            if (target is null || !await CoveredAsync(assignments, target.Scope, now, cancellationToken))
                throw new AccessCommandException("resourceNotFound", "Integration token not found.");
        }, async () =>
        {
            if (target!.RevokedAt is null)
                await tokens.RevokeAsync(target, actorId, now, reason, cancellationToken);
        }, cancellationToken);
    }

    public async Task<IntegrationToken?> AuthenticateAsync(string secret, CancellationToken cancellationToken)
    {
        if (!secret.StartsWith(Prefix, StringComparison.Ordinal) || secret.Length != Prefix.Length + 64) return null;
        var record = await tokens.FindByHashAsync(Hash(secret), cancellationToken);
        return await IsCurrentAsync(record, cancellationToken) ? record : null;
    }

    public async Task<IntegrationToken?> AuthorizeAsync(Guid tokenId, Guid subjectId, string permission,
        Func<Role, bool> allowsOperation, CancellationToken cancellationToken)
    {
        var token = await tokens.FindAsync(tokenId, cancellationToken);
        if (token is null || token.SubjectId != subjectId || !token.Permissions.Contains(permission, StringComparer.Ordinal)
            || !await IsCurrentAsync(token, cancellationToken))
            return null;
        var issuer = await access.ListAssignmentsAsync(token.IssuerId, cancellationToken);
        var subject = await access.ListAssignmentsAsync(subjectId, cancellationToken);
        var now = clock.UtcNow;
        if (!await CoveredAsync(ForPermission(issuer.Where(x => allowsOperation(x.Role)), permission), token.Scope, now, cancellationToken)
            || !await CoveredAsync(ForPermission(subject.Where(x => allowsOperation(x.Role)), permission), token.Scope, now, cancellationToken))
            return null;
        return token;
    }

    private async Task<bool> IsCurrentAsync(IntegrationToken? token, CancellationToken cancellationToken) =>
        token is { RevokedAt: null } && token.ExpiresAt > clock.UtcNow
        && await tokens.IsActiveAsync(token.SubjectId, true, cancellationToken)
        && await tokens.IsActiveAsync(token.IssuerId, false, cancellationToken);

    private async Task RequireAdministratorAsync(Guid id, AccessScope scope, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var assignments = await scopes.AdministratorScopesAsync(id, cancellationToken);
        if (!await CoveredAsync(assignments, scope, now, cancellationToken))
            throw new AccessCommandException("permissionDenied", "Administrator access at the requested scope is required.");
    }

    private async Task RequireActiveScopeAsync(AccessScope scope, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (scope.Kind == ScopeKind.Region && !await scopes.IsActiveRegionAsync(scope.RegionId!.Value, cancellationToken)
            || scope.Kind == ScopeKind.Branches && (await scopes.LocateBranchesAsync(scope.BranchIds.ToArray(), now, true, cancellationToken)).Count != scope.BranchIds.Count)
            throw new AccessCommandException("resourceNotFound", "Active scope not found.");
    }

    private async Task<bool> CoveredAsync(IReadOnlyList<AccessScope> grants, AccessScope target, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (grants.Any(x => x.Kind == ScopeKind.Network)) return true;
        if (target.Kind == ScopeKind.Network) return false;
        if (target.Kind == ScopeKind.Region)
            return grants.Any(x => x.Kind == ScopeKind.Region && x.RegionId == target.RegionId);
        var branchIds = target.BranchIds.ToArray();
        var branches = await scopes.LocateBranchesAsync(branchIds, now, false, cancellationToken);
        return branches.Count == branchIds.Length && branches.All(branch => grants.Any(g => g.Covers(branch)));
    }

    private static AccessScope[] ForPermission(IEnumerable<RoleAssignment> roles, string permission) =>
        roles.Where(x => !x.Archived && CurrentAccess.Permissions(x.Role).Contains(permission, StringComparer.Ordinal))
            .Select(x => x.Scope).ToArray();

    private Guid HumanActor() => actor.IsAuthenticated && actor.UserId is { } id && actor.IntegrationTokenId is null
        ? id : throw new AccessCommandException("unauthenticated", "A human session is required.");

    private static DateTimeOffset Timestamp(DateTimeOffset time)
    {
        var utc = time.ToUniversalTime();
        return utc.AddTicks(-(utc.Ticks % 10));
    }

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
