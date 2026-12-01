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

internal static class BranchHistoryEndpoints
{
    internal static void MapBranchHistoryEndpoints(this RouteGroupBuilder branches)
    {
        var group = branches.MapGroup("/{id}/history");
        group.MapGet("", ListAsync).WithName("listBranchHistory");
        group.MapPost("", AddAsync).WithName("addBranchHistory").Accepts<BranchHistoryRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, string id, BranchDirectory branches)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await branches.ListHistoryAsync(ResourceId(id), filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> AddAsync(HttpContext http, string id, BranchDirectory branches,
        AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<BranchHistoryRequest>(http);
        if (request.Period is null || request.RegionId == Guid.Empty) throw InvalidRequest();
        var from = Timestamp(request.Period.From);
        DateTimeOffset? to = request.Period.To is null ? null : Timestamp(request.Period.To);
        if (to <= from)
            throw new AccessCommandException("invalidBranchData", "A history period must be nonempty.");
        var reason = BranchEndpoints.RequiredText(request.Reason, 500);
        var parameters = BranchEndpoints.Parameters(request.RegionId, request.Area, request.Timezone, request.OpeningHours);
        var branchId = ResourceId(id);
        var history = await branches.AddHistoryAsync(branchId, ExpectedVersion(http), new EffectivePeriod(from, to),
            parameters, reason, CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        http.Response.Headers.ETag = ETag(history.Version);
        return Results.Created($"/api/v1/branches/{branchId:D}/history/{history.Id:D}", Map(history));
    }

    internal static DateTimeOffset Timestamp(string? text)
    {
        if (!TryTimestamp(text, out var timestamp)) throw InvalidRequest();
        return timestamp.ToUniversalTime().AddTicks(-(timestamp.Ticks % 10));
    }

    private static BranchHistoryResponse Map(BranchHistoryView history) =>
        new(history.Id, history.Version.ToString(CultureInfo.InvariantCulture), new(history.From, history.To), history.RegionId,
            history.Area.ToString("0.############", CultureInfo.InvariantCulture), history.Timezone,
            BranchEndpoints.Schedule(history.Weekly, history.Exceptions), history.Reason, history.CreatedAt,
            history.UpdatedAt, history.Archived);
}
