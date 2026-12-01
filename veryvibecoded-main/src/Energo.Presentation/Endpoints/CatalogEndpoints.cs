using System.Globalization;
using System.Text;
using System.Text.Json;
using Energo.Application.Modules.Customization;
using Energo.Contracts;
using Energo.Domain.Modules.Customization;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

public static class CatalogEndpoints
{
    public static void MapCatalogEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/catalogs").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapCatalogEntryEndpoints();
        group.MapGet("", ListAsync).WithName("listCatalogs");
        group.MapPost("", CreateAsync).WithName("createCatalog").Accepts<CatalogRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getCatalog");
        group.MapPut("/{id}", UpdateAsync).WithName("updateCatalog").Accepts<CatalogRequest>("application/json");
        group.MapPost("/{id}/archive", ArchiveAsync).WithName("archiveCatalog").Accepts<UserArchiveRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, CatalogService service)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListAsync(filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, CatalogService service) =>
        Reply(http, await service.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, CatalogService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<CatalogRequest>(http);
        var kind = Validate(request);
        var catalog = await service.CreateAsync(request.Code!, request.Name!, kind, CommandKey(http, request, fingerprint),
            http.RequestAborted);
        return Reply(http, catalog, created: true);
    }

    private static async Task<IResult> UpdateAsync(HttpContext http, string id, CatalogService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<CatalogRequest>(http);
        var kind = Validate(request);
        var catalog = await service.UpdateAsync(ResourceId(id), ExpectedVersion(http), request.Code!, request.Name!, kind,
            CommandKey(http, request, fingerprint), http.RequestAborted);
        return Reply(http, catalog);
    }

    private static async Task<IResult> ArchiveAsync(HttpContext http, string id, CatalogService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.EnumerateRunes().Count() > 2000) throw InvalidRequest();
        var catalog = await service.ArchiveAsync(ResourceId(id), ExpectedVersion(http), request.Reason,
            CommandKey(http, request, fingerprint), http.RequestAborted);
        return Reply(http, catalog);
    }

    private static CatalogKind Validate(CatalogRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Code) || request.Code.EnumerateRunes().Count() > 80
            || string.IsNullOrWhiteSpace(request.Name) || request.Name.EnumerateRunes().Count() > 500)
            throw InvalidRequest();
        return request.Kind switch
        {
            "objectTypes" => CatalogKind.ObjectTypes, "equipmentTypes" => CatalogKind.EquipmentTypes,
            "workTypes" => CatalogKind.WorkTypes, "resources" => CatalogKind.Resources, "custom" => CatalogKind.Custom,
            _ => throw InvalidRequest()
        };
    }

    private static IResult Reply(HttpContext http, CatalogView catalog, bool created = false)
    {
        http.Response.Headers.ETag = ETag(catalog.Version);
        var response = Map(catalog);
        return created ? Results.Created($"/api/v1/catalogs/{catalog.Id:D}", response) : Results.Ok(response);
    }

    private static CatalogResponse Map(CatalogView catalog) => new(catalog.Id, catalog.Version.ToString(CultureInfo.InvariantCulture),
        catalog.Code, catalog.Name, JsonNamingPolicy.CamelCase.ConvertName(catalog.Kind.ToString()), catalog.CreatedAt,
        catalog.UpdatedAt, catalog.Archived);
}
