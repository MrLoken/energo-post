using System.Globalization;
using System.Text;
using Energo.Application.Modules.Registry;
using Energo.Contracts;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

public static class RegionEndpoints
{
    public static void MapRegionEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/regions").RequireAuthorization().WithAccessCommandErrors().WithMetadata(new IntegrationAuthentication());
        group.MapGet("", ListAsync).WithName("listRegions");
        group.MapPost("", CreateAsync).WithName("createRegion").Accepts<RegionRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getRegion");
        group.MapPut("/{id}", UpdateAsync).WithName("updateRegion").Accepts<RegionRequest>("application/json");
        group.MapPost("/{id}/archive", ArchiveAsync).WithName("archiveRegion").Accepts<UserArchiveRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, RegionService service)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListAsync(filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, RegionService service) =>
        Reply(http, await service.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, RegionService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<RegionRequest>(http);
        Validate(request);
        var region = await service.CreateAsync(request.Code!, request.Name!, CommandKey(http, request, fingerprint), http.RequestAborted);
        return Reply(http, region, created: true);
    }

    private static async Task<IResult> UpdateAsync(HttpContext http, string id, RegionService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<RegionRequest>(http);
        Validate(request);
        var region = await service.UpdateAsync(ResourceId(id), ExpectedVersion(http), request.Code!, request.Name!,
            CommandKey(http, request, fingerprint), http.RequestAborted);
        return Reply(http, region);
    }

    private static async Task<IResult> ArchiveAsync(HttpContext http, string id, RegionService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.EnumerateRunes().Count() > 2000) throw InvalidRequest();
        var region = await service.ArchiveAsync(ResourceId(id), ExpectedVersion(http), request.Reason,
            CommandKey(http, request, fingerprint), http.RequestAborted);
        return Reply(http, region);
    }

    private static void Validate(RegionRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Code) || request.Code.EnumerateRunes().Count() > 50
            || string.IsNullOrWhiteSpace(request.Name) || request.Name.EnumerateRunes().Count() > 500)
            throw InvalidRequest();
    }

    private static IResult Reply(HttpContext http, RegionView region, bool created = false)
    {
        http.Response.Headers.ETag = ETag(region.Version);
        var response = Map(region);
        return created ? Results.Created($"/api/v1/regions/{region.Id:D}", response) : Results.Ok(response);
    }

    private static RegionResponse Map(RegionView region) => new(region.Id, region.Version.ToString(CultureInfo.InvariantCulture),
        region.Code, region.Name, region.CreatedAt, region.UpdatedAt, region.Archived);
}
