using System.Globalization;
using System.Text;
using Energo.Application.Modules.Customization;
using Energo.Contracts;
using Energo.Domain.Modules.Calculation;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

public static class ResourceEndpoints
{
    public static void MapResourceEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/resources").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapGet("", ListAsync).WithName("listResources");
        group.MapPost("", CreateAsync).WithName("createResource").Accepts<ResourceRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getResource");
        group.MapPost("/{id}/archive", ArchiveAsync).WithName("archiveResource").Accepts<UserArchiveRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, ResourceService service)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListAsync(filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, ResourceService service) =>
        Reply(http, await service.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, ResourceService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<ResourceRequest>(http);
        if (string.IsNullOrWhiteSpace(request.Code) || request.Code.EnumerateRunes().Count() > 500
            || string.IsNullOrWhiteSpace(request.Name) || request.Name.EnumerateRunes().Count() > 500
            || request.BaseUnitId == Guid.Empty)
            throw InvalidRequest();

        var dimension = request.Dimension switch
        {
            "energy" => Dimension.Energy, "volume" => Dimension.Volume, "custom" => Dimension.Custom,
            _ => throw InvalidRequest()
        };
        var resource = await service.CreateAsync(request.Code, request.Name, dimension, request.BaseUnitId, CommandKey(http, request, fingerprint),
            http.RequestAborted);
        return Reply(http, resource, created: true);
    }

    private static async Task<IResult> ArchiveAsync(HttpContext http, string id, ResourceService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.EnumerateRunes().Count() > 2000) throw InvalidRequest();
        var resource = await service.ArchiveAsync(ResourceId(id), ExpectedVersion(http), request.Reason,
            CommandKey(http, request, fingerprint), http.RequestAborted);
        return Reply(http, resource);
    }

    private static IResult Reply(HttpContext http, ResourceView resource, bool created = false)
    {
        http.Response.Headers.ETag = ETag(resource.Version);
        var response = Map(resource);
        return created ? Results.Created($"/api/v1/resources/{resource.Id:D}", response) : Results.Ok(response);
    }

    private static ResourceResponse Map(ResourceView resource)
    {
        var dimension = (Dimension)resource.Dimension switch
        {
            Dimension.Energy => "energy", Dimension.Volume => "volume", _ => "custom"
        };
        return new(resource.Id, resource.Version.ToString(CultureInfo.InvariantCulture), resource.Code, resource.Name,
            dimension, resource.BaseUnitId, resource.CreatedAt, resource.UpdatedAt, resource.Archived);
    }
}
