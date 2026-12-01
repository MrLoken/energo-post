using System.Globalization;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Registry;
using Energo.Contracts;
using Energo.Domain.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

internal static class SpaceHistoryEndpoints
{
    internal static void MapSpaceHistoryEndpoints(this RouteGroupBuilder spaces)
    {
        var group = spaces.MapGroup("/{id}/history");
        group.MapGet("", ListAsync).WithName("listSpaceHistory");
        group.MapPost("", AddAsync).WithName("addSpaceHistory").Accepts<SpaceHistoryRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, string id, Spaces spaces)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await spaces.ListHistoryAsync(ResourceId(id), filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> AddAsync(HttpContext http, string id, Spaces spaces, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<SpaceHistoryRequest>(http);
        var area = FieldValueHttp.ReadDecimal(request.Area);
        if (area < 0 || request.Period is null) throw InvalidRequest();
        if (area == 0) throw new AccessCommandException("invalidBranchData", "Space area must be positive.");
        var from = BranchHistoryEndpoints.Timestamp(request.Period.From);
        DateTimeOffset? to = request.Period.To is null ? null : BranchHistoryEndpoints.Timestamp(request.Period.To);
        if (to <= from) throw new AccessCommandException("invalidBranchData", "A history period must be nonempty.");

        var spaceId = ResourceId(id);
        var history = await spaces.AddHistoryAsync(spaceId, ExpectedVersion(http), new EffectivePeriod(from, to), area,
            BranchEndpoints.RequiredText(request.Reason, 500), CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        http.Response.Headers.ETag = ETag(history.Version);
        return Results.Created($"/api/v1/spaces/{spaceId:D}/history/{history.Id:D}", Map(history));
    }

    private static SpaceHistoryResponse Map(SpaceHistoryView history) =>
        new(history.Id, history.Version.ToString(CultureInfo.InvariantCulture), new(history.From, history.To),
            history.Area.ToString("0.############", CultureInfo.InvariantCulture), history.Reason, history.CreatedAt,
            history.UpdatedAt, history.Archived);
}
