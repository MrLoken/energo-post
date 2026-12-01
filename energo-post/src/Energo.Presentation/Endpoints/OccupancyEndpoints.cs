using System.Globalization;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Registry;
using Energo.Contracts;
using Energo.Domain.Common;
using Energo.Domain.Modules.Registry;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

public static class OccupancyEndpoints
{
    public static void MapOccupancyEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/occupancy").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapGet("", ListAsync).WithName("listOccupancies");
        group.MapPost("", CreateAsync).WithName("createOccupancy").Accepts<AttendanceRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getOccupancy");
        group.MapPost("/{id}/correct", CorrectAsync).WithName("correctOccupancy").Accepts<AttendanceCorrectionRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, Occupancies service)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListAsync(filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, Occupancies service) =>
        Reply(http, await service.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, Occupancies service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<AttendanceRequest>(http);
        var value = await service.CreateAsync(Parse(request), CommandKey(http, request, fingerprint, canonical: true),
            http.RequestAborted);
        return Reply(http, value, true);
    }

    private static async Task<IResult> CorrectAsync(HttpContext http, string id, Occupancies service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<AttendanceCorrectionRequest>(http);
        var value = await service.CorrectAsync(ResourceId(id), ExpectedVersion(http), Parse(request.Replacement),
            BranchEndpoints.RequiredText(request.Reason, 500), CommandKey(http, request, fingerprint, canonical: true),
            http.RequestAborted);
        return Reply(http, value);
    }

    private static AttendanceInput Parse(AttendanceRequest? request)
    {
        if (request is null || request.BranchId == Guid.Empty || request.Period is null
            || request.Visitors is not >= 0 || request.Source is not ("manual" or "import" or "integration")
            || request.Estimated is null || request.ExternalIds is not { Length: <= 200 })
            throw InvalidRequest();
        var from = BranchHistoryEndpoints.Timestamp(request.Period.From);
        var to = BranchHistoryEndpoints.Timestamp(request.Period.To);
        if (from >= to) throw new AccessCommandException("invalidAttendance", "The attendance period must be nonempty.");
        var aliases = request.ExternalIds.Select(x => new AttendanceExternalId(
            BranchEndpoints.RequiredText(x?.Source, 80).Trim(), BranchEndpoints.RequiredText(x?.Value, 200).Trim())).ToArray();
        if (aliases.Distinct().Count() != aliases.Length) throw InvalidRequest();
        return new(request.BranchId, new Period(from, to), request.Visitors.Value, request.Source,
            request.Estimated.Value, aliases);
    }

    private static IResult Reply(HttpContext http, AttendanceView value, bool created = false)
    {
        http.Response.Headers.ETag = ETag(value.Version);
        var result = Map(value);
        return created ? Results.Created($"/api/v1/occupancy/{value.Id:D}", result) : Results.Ok(result);
    }

    private static AttendanceResponse Map(AttendanceView value) =>
        new(value.Id, value.Version.ToString(CultureInfo.InvariantCulture), value.BranchId, new(value.From, value.To),
            value.Visitors, value.Source, value.Estimated, value.ExternalIds.Select(x => new ExternalIdRequest(x.Source, x.Value)).ToArray(),
            value.CreatedAt, value.UpdatedAt, value.Archived, new(value.RevisionInfo.Revision, value.RevisionInfo.SupersedesId,
                value.RevisionInfo.Reason, value.RevisionInfo.CreatedAt, value.RevisionInfo.CreatedBy));
}
