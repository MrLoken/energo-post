using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Registry;
using Energo.Domain.Modules.Access;

namespace Energo.Application.Modules.Access;

public sealed class ScopedRoleAccess(ICurrentActor actor, ICurrentAccessReader access, IntegrationTokens integrations,
    IIntegrationTokenStore accounts)
{
    internal Task<BranchSecurity> AuthorizeAsync(string permission, Func<Role, bool> allowed,
        CancellationToken cancellationToken, bool required = true)
    {
        var id = actor.IsAuthenticated && actor.UserId is { } userId && userId != Guid.Empty
            ? userId : throw new AccessCommandException("unauthenticated", "Authentication required.");
        return AuthorizeSubjectAsync(id, actor.IntegrationTokenId, permission, allowed, cancellationToken, required);
    }

    internal async Task<BranchSecurity> AuthorizeSubjectAsync(Guid id, Guid? integrationTokenId, string permission,
        Func<Role, bool> allowed, CancellationToken cancellationToken, bool required = true)
    {
        if (integrationTokenId is { } tokenId)
        {
            var token = await integrations.AuthorizeAsync(tokenId, id, permission, allowed, cancellationToken);
            if (token is null && !required) return new([], "");
            if (token is null) throw new AccessCommandException("permissionDenied", "The token does not grant the required permission.");
            return new([token.Scope], token.Id.ToString("D"));
        }

        if (await access.FindUserAsync(id, cancellationToken) is null)
            throw new AccessCommandException("unauthenticated", "Authentication required.");
        return await RoleGrantsAsync(id, permission, allowed, cancellationToken, required);
    }

    internal async Task<BranchSecurity> AuthorizeServiceSubjectAsync(Guid id, string permission, Func<Role, bool> allowed,
        CancellationToken cancellationToken)
    {
        if (!await accounts.IsActiveAsync(id, true, cancellationToken))
            throw new AccessCommandException("permissionDenied", "The service subject is inactive.");
        return await RoleGrantsAsync(id, permission, allowed, cancellationToken, required: true);
    }

    private async Task<BranchSecurity> RoleGrantsAsync(Guid id, string permission, Func<Role, bool> allowed,
        CancellationToken cancellationToken, bool required)
    {
        var roles = (await access.ListAssignmentsAsync(id, cancellationToken))
            .Where(x => !x.Archived && allowed(x.Role) && CurrentAccess.Permissions(x.Role).Contains(permission, StringComparer.Ordinal))
            .OrderBy(x => x.Id).ToArray();
        if (required && roles.Length == 0) throw new AccessCommandException("permissionDenied", "The required permission is missing.");
        return new(roles.Select(x => x.Scope).ToArray(), JsonSerializer.Serialize(roles.Select(x => new { x.Id, x.Version })));
    }
}
