using System.Text;
using Energo.Application.Modules.Access;
using Energo.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

public static class IntegrationTokenEndpoints
{
    public static void MapIntegrationTokenEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/integration-tokens").RequireAuthorization().WithAccessCommandErrors();
        group.MapPost("", IssueAsync).WithName("issueIntegrationToken").Accepts<IntegrationTokenRequest>("application/json");
        group.MapPost("/{id}/revoke", RevokeAsync).WithName("revokeIntegrationToken").Accepts<UserArchiveRequest>("application/json");
    }

    private static async Task<IResult> IssueAsync(HttpContext http, IntegrationTokens service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<IntegrationTokenRequest>(http);
        if (request.SubjectId == Guid.Empty || string.IsNullOrWhiteSpace(request.Name) || request.Name.EnumerateRunes().Count() > 500
            || request.Permissions is not { Length: <= 100 } permissions
            || permissions.Any(x => string.IsNullOrWhiteSpace(x) || x.EnumerateRunes().Count() > 500)
            || !TryTimestamp(request.ExpiresAt, out var expiry))
            throw InvalidRequest();

        var token = await service.IssueAsync(request.SubjectId, request.Name, permissions, ParseScope(request.Scope),
            expiry, CommandKey(http, request, fingerprint), http.RequestAborted);
        http.Response.Headers.ETag = ETag(1);
        return Results.Created($"/api/v1/integration-tokens/{token.Id:D}",
            new IntegrationTokenIssuedResponse(token.Id, token.Token, token.ExpiresAt));
    }

    private static async Task<IResult> RevokeAsync(HttpContext http, string id, IntegrationTokens service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.EnumerateRunes().Count() > 2000) throw InvalidRequest();
        await service.RevokeAsync(ResourceId(id), request.Reason, CommandKey(http, request, fingerprint), http.RequestAborted);
        return Results.NoContent();
    }

}
