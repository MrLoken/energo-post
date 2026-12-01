using System.Globalization;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Registry;
using Energo.Contracts;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

public static class SpaceEndpoints
{
    public static void MapSpaceEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/spaces").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapSpaceHistoryEndpoints();
        group.MapGet("", ListAsync).WithName("listSpaces");
        group.MapPost("", CreateAsync).WithName("createSpace").Accepts<SpaceRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getSpace");
        group.MapPut("/{id}", UpdateAsync).WithName("updateSpace").Accepts<SpaceRequest>("application/json");
        group.MapPost("/{id}/archive", ArchiveAsync).WithName("archiveSpace").Accepts<UserArchiveRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, Spaces service)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListAsync(filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, Spaces service) =>
        Reply(http, await service.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, Spaces service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<SpaceRequest>(http);
        var space = await service.CreateAsync(Parse(request), CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, space, true);
    }

    private static async Task<IResult> UpdateAsync(HttpContext http, string id, Spaces service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<SpaceRequest>(http);
        var space = await service.UpdateAsync(ResourceId(id), ExpectedVersion(http), Parse(request),
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, space);
    }

    private static async Task<IResult> ArchiveAsync(HttpContext http, string id, Spaces service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        var space = await service.ArchiveAsync(ResourceId(id), ExpectedVersion(http), BranchEndpoints.RequiredText(request.Reason, 2000),
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, space);
    }

    private static SpaceInput Parse(SpaceRequest request)
    {
        if (request.BranchId == Guid.Empty || request.Floor is not (>= -10 and <= 300)) throw InvalidRequest();
        var area = FieldValueHttp.ReadDecimal(request.Area);
        if (area < 0) throw InvalidRequest();
        if (area == 0) throw new AccessCommandException("invalidBranchData", "Space area must be positive.");
        return new(request.BranchId, BranchEndpoints.RequiredText(request.Name, 500), request.Floor.Value, area,
            FieldValueHttp.Read(request.Fields));
    }

    private static IResult Reply(HttpContext http, SpaceView space, bool created = false)
    {
        http.Response.Headers.ETag = ETag(space.Version);
        var result = Map(space);
        return created ? Results.Created($"/api/v1/spaces/{space.Id:D}", result) : Results.Ok(result);
    }

    private static SpaceResponse Map(SpaceView s) =>
        new(s.Id, s.Version.ToString(CultureInfo.InvariantCulture), s.BranchId, s.Name, s.Floor,
            s.Area.ToString("0.############", CultureInfo.InvariantCulture), s.Fields.ToDictionary(x => x.Key, x => FieldValueHttp.Write(x.Value)),
            s.CreatedAt, s.UpdatedAt, s.Archived);
}
