using System.Globalization;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Calculation;
using Energo.Contracts;
using Energo.Domain.Common;
using Energo.Domain.Modules.Calculation;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;
using static Energo.Presentation.Endpoints.BranchHistoryEndpoints;

namespace Energo.Presentation.Endpoints;

public static class AllocationEndpoints
{
    public static void MapAllocationEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/allocation-rules").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapGet("", ListAsync).WithName("listAllocationRules");
        group.MapPost("", CreateAsync).WithName("createAllocationRule").Accepts<AllocationRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getAllocationRule");
        group.MapPost("/{id}/publish", PublishAsync).WithName("publishAllocationRule").Accepts<UserArchiveRequest>("application/json");
        group.MapPost("/{id}/archive", ArchiveAsync).WithName("archiveAllocationRule").Accepts<UserArchiveRequest>("application/json");
        group.MapPost("/{id}/correct", CorrectAsync).WithName("correctAllocationRule").Accepts<AllocationCorrectionRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, AllocationService service)
    {
        var (directory, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListAsync(directory, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, AllocationService service) =>
        Reply(http, await service.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, AllocationService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<AllocationRequest>(http);
        return Reply(http, await service.CreateAsync(Parse(request), CommandKey(http, request, fingerprint, canonical: true),
            http.RequestAborted), true);
    }

    private static async Task<IResult> CorrectAsync(HttpContext http, string id, AllocationService service,
        AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<AllocationCorrectionRequest>(http);
        return Reply(http, await service.CorrectAsync(ResourceId(id), ExpectedVersion(http), Parse(request.Replacement),
            BranchEndpoints.RequiredText(request.Reason, 500), CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted));
    }

    private static async Task<IResult> PublishAsync(HttpContext http, string id, AllocationService service,
        AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        return Reply(http, await service.PublishAsync(ResourceId(id), ExpectedVersion(http),
            BranchEndpoints.RequiredText(request.Reason, 500), CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted));
    }

    private static async Task<IResult> ArchiveAsync(HttpContext http, string id, AllocationService service,
        AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        return Reply(http, await service.ArchiveAsync(ResourceId(id), ExpectedVersion(http),
            BranchEndpoints.RequiredText(request.Reason, 2000), CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted));
    }

    private static AllocationInput Parse(AllocationRequest? request)
    {
        if (request is null || request.MeteringPointId == Guid.Empty || request.Period is null
            || request.Recipients is not { Length: <= 200 } recipients
            || recipients.Any(x => x is null || x.BranchId == Guid.Empty || x.SpaceId == Guid.Empty))
            throw InvalidRequest();
        var from = Timestamp(request.Period.From);
        DateTimeOffset? to = request.Period.To is { } end ? Timestamp(end) : null;
        if (to <= from) throw new AccessCommandException("invalidMeteringData", "The allocation period must be nonempty.");
        var method = request.Method switch
        {
            "fixedShares" => AllocationMethod.FixedShares,
            "area" => AllocationMethod.HistoricalArea,
            _ => throw InvalidRequest()
        };
        return new(request.MeteringPointId, new EffectivePeriod(from, to), method,
            recipients.Select(x => new AllocationRecipientInput(x.BranchId, x.SpaceId,
                x.Share is { } share ? ReadingEndpoints.ReadQuantity(share) : null)).ToArray(), BranchEndpoints.RequiredText(request.Reason, 500));
    }

    private static IResult Reply(HttpContext http, AllocationView rule, bool created = false)
    {
        http.Response.Headers.ETag = ETag(rule.Version);
        var response = Map(rule);
        return created ? Results.Created($"/api/v1/allocation-rules/{rule.Id:D}", response) : Results.Ok(response);
    }

    private static AllocationResponse Map(AllocationView value) => new(value.Id, value.Version.ToString(CultureInfo.InvariantCulture),
        value.PointId, new(value.From, value.To), value.Method == AllocationMethod.FixedShares ? "fixedShares" : "area",
        value.Recipients.Select(x => new AllocationRecipientWire(x.BranchId, x.SpaceId,
            x.Share?.ToString("0.############", CultureInfo.InvariantCulture))).ToArray(), value.Reason,
        value.Archived ? "retired" : value.Published ? "published" : "draft", value.CreatedAt, value.UpdatedAt, value.Archived);
}
