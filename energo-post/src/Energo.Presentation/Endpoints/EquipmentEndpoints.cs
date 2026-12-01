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

public static class EquipmentEndpoints
{
    public static void MapEquipmentEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/equipment").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapGet("", ListAsync).WithName("listEquipments");
        group.MapPost("", CreateAsync).WithName("createEquipment").Accepts<EquipmentRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getEquipment");
        group.MapPut("/{id}", UpdateAsync).WithName("updateEquipment").Accepts<EquipmentRequest>("application/json");
        group.MapPost("/{id}/archive", ArchiveAsync).WithName("archiveEquipment").Accepts<UserArchiveRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, EquipmentService service)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListAsync(filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, EquipmentService service) =>
        Reply(http, await service.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, EquipmentService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<EquipmentRequest>(http);
        var equipment = await service.CreateAsync(Parse(request), CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, equipment, true);
    }

    private static async Task<IResult> UpdateAsync(HttpContext http, string id, EquipmentService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<EquipmentRequest>(http);
        var equipment = await service.UpdateAsync(ResourceId(id), ExpectedVersion(http), Parse(request),
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, equipment);
    }

    private static async Task<IResult> ArchiveAsync(HttpContext http, string id, EquipmentService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        var equipment = await service.ArchiveAsync(ResourceId(id), ExpectedVersion(http), BranchEndpoints.RequiredText(request.Reason, 2000),
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, equipment);
    }

    private static EquipmentInput Parse(EquipmentRequest request)
    {
        if (request.BranchId == Guid.Empty || request.TypeId == Guid.Empty || request.SpaceId == Guid.Empty
            || request.FileIds is not { Length: <= 200 } files || files.Contains(Guid.Empty) || files.Distinct().Count() != files.Length)
            throw InvalidRequest();
        var serial = request.SerialNumber is null ? null : BranchEndpoints.RequiredText(request.SerialNumber, 500);
        return new(request.BranchId, request.SpaceId, request.TypeId, BranchEndpoints.RequiredText(request.Name, 500), serial,
            request.InstalledOn, FieldValueHttp.Read(request.Fields), files);
    }

    private static IResult Reply(HttpContext http, EquipmentView equipment, bool created = false)
    {
        http.Response.Headers.ETag = ETag(equipment.Version);
        var result = Map(equipment);
        return created ? Results.Created($"/api/v1/equipment/{equipment.Id:D}", result) : Results.Ok(result);
    }

    private static EquipmentResponse Map(EquipmentView equipment) =>
        new(equipment.Id, equipment.Version.ToString(CultureInfo.InvariantCulture), equipment.BranchId, equipment.SpaceId, equipment.TypeId,
            equipment.Name, equipment.SerialNumber, equipment.InstalledOn, equipment.FileIds,
            equipment.Fields.ToDictionary(x => x.Key, x => FieldValueHttp.Write(x.Value)), equipment.CreatedAt,
            equipment.UpdatedAt, equipment.Archived);
}
