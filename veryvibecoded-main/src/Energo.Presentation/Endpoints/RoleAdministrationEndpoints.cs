using System.Globalization;
using System.Text;
using Energo.Application.Modules.Access;
using Energo.Contracts;
using Energo.Domain.Modules.Access;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

public static class RoleAdministrationEndpoints
{
    public static void MapRoleAdministrationEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/role-assignments").RequireAuthorization().WithAccessCommandErrors();
        group.MapGet("", ListAsync).WithName("listRoleAssignments");
        group.MapGet("/{id}", GetAsync).WithName("getRoleAssignment");
        group.MapPost("", CreateAsync).WithName("createRoleAssignment").Accepts<RoleAssignmentCreateRequest>("application/json");
        group.MapPost("/{id}/archive", ArchiveAsync).WithName("archiveRoleAssignment").Accepts<UserArchiveRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, AccessDirectory directory)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await directory.ListRolesAsync(filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, RoleAdministration roles) =>
        Reply(http, await roles.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, RoleAdministration roles, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<RoleAssignmentCreateRequest>(http);
        if (request.UserId == Guid.Empty) throw InvalidRequest();
        var role = request.Role switch
        {
            "employee" => Role.Employee,
            "manager" => Role.Manager,
            "operations" => Role.Operations,
            "regionalManager" => Role.RegionalManager,
            "administrator" => Role.Administrator,
            _ => throw InvalidRequest()
        };
        var scope = ParseScope(request.Scope);
        var result = await roles.CreateAsync(request.UserId, role, scope, CommandKey(http, request, fingerprint), http.RequestAborted);
        return Reply(http, result, created: true);
    }

    private static async Task<IResult> ArchiveAsync(HttpContext http, string id, RoleAdministration roles, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.EnumerateRunes().Count() > 2000) throw InvalidRequest();
        var result = await roles.ArchiveAsync(ResourceId(id), ExpectedVersion(http), request.Reason,
            CommandKey(http, request, fingerprint), http.RequestAborted);
        return Reply(http, result);
    }

    private static IResult Reply(HttpContext http, ManagedRoleAssignment role, bool created = false)
    {
        http.Response.Headers.ETag = ETag(role.Version);
        var response = Map(role);
        return created ? Results.Created($"/api/v1/role-assignments/{role.Id:D}", response) : Results.Ok(response);
    }

    private static RoleAssignmentResponse Map(ManagedRoleAssignment role)
    {
        var scopeKind = role.ScopeKind switch
        {
            ScopeKind.Network => "network",
            ScopeKind.Region => "region",
            ScopeKind.Branches => "branches",
            _ => throw new InvalidOperationException("Unknown scope kind.")
        };
        var roleName = JsonNamingPolicyName(role.Role);
        return new RoleAssignmentResponse(role.Id, role.Version.ToString(CultureInfo.InvariantCulture), role.UserId,
            roleName, new(scopeKind, role.RegionId, role.BranchIds), role.CreatedAt, role.UpdatedAt, role.Archived);
    }

    private static string JsonNamingPolicyName(Role role) => System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(role.ToString());
}
