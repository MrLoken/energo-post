using System.Globalization;
using System.Text;
using Energo.Application.Modules.Customization;
using Energo.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

internal static class CatalogEntryEndpoints
{
    internal static void MapCatalogEntryEndpoints(this RouteGroupBuilder catalogs)
    {
        var group = catalogs.MapGroup("/{catalogId}/entries");
        group.MapGet("", ListAsync).WithName("listCatalogEntries");
        group.MapPost("", CreateAsync).WithName("createCatalogEntry").Accepts<CatalogEntryRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getCatalogEntry");
        group.MapPut("/{id}", UpdateAsync).WithName("updateCatalogEntry").Accepts<CatalogEntryRequest>("application/json");
        group.MapPost("/{id}/archive", ArchiveAsync).WithName("archiveCatalogEntry").Accepts<UserArchiveRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, string catalogId, CatalogEntries service)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListAsync(ResourceId(catalogId), filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string catalogId, string id, CatalogEntries service) =>
        Reply(http, ResourceId(catalogId), await service.GetAsync(ResourceId(catalogId), ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, string catalogId, CatalogEntries service,
        AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<CatalogEntryRequest>(http);
        Validate(request);
        var catalog = ResourceId(catalogId);
        var item = await service.CreateAsync(catalog, ExpectedVersion(http), request.Code!, request.Name!,
            FieldValueHttp.Read(request.Fields), CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, catalog, item, true);
    }

    private static async Task<IResult> UpdateAsync(HttpContext http, string catalogId, string id, CatalogEntries service,
        AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<CatalogEntryRequest>(http);
        Validate(request);
        var catalog = ResourceId(catalogId);
        var item = await service.UpdateAsync(catalog, ResourceId(id), ExpectedVersion(http), request.Code!, request.Name!,
            FieldValueHttp.Read(request.Fields), CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, catalog, item);
    }

    private static async Task<IResult> ArchiveAsync(HttpContext http, string catalogId, string id, CatalogEntries service,
        AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.EnumerateRunes().Count() > 2000) throw InvalidRequest();
        var catalog = ResourceId(catalogId);
        var item = await service.ArchiveAsync(catalog, ResourceId(id), ExpectedVersion(http), request.Reason,
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, catalog, item);
    }

    private static void Validate(CatalogEntryRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Code) || request.Code.EnumerateRunes().Count() > 500
            || string.IsNullOrWhiteSpace(request.Name) || request.Name.EnumerateRunes().Count() > 500)
            throw InvalidRequest();
    }

    private static IResult Reply(HttpContext http, Guid catalogId, CatalogEntryView entry, bool created = false)
    {
        http.Response.Headers.ETag = ETag(entry.Version);
        var response = Map(entry);
        return created ? Results.Created($"/api/v1/catalogs/{catalogId:D}/entries/{entry.Id:D}", response) : Results.Ok(response);
    }

    private static CatalogEntryResponse Map(CatalogEntryView x) => new(x.Id, x.Version.ToString(CultureInfo.InvariantCulture),
        x.Code, x.Name, x.Fields.ToDictionary(f => f.Key, f => FieldValueHttp.Write(f.Value)), x.CreatedAt, x.UpdatedAt, x.Archived);
}
