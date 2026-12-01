using System.Globalization;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Metering;
using Energo.Contracts;
using Energo.Domain.Common;
using Energo.Domain.Modules.Metering;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;
using static Energo.Presentation.Endpoints.BranchHistoryEndpoints;
using static Energo.Presentation.Endpoints.ReadingEndpoints;

namespace Energo.Presentation.Endpoints;

public static class PeriodVolumeEndpoints
{
    public static void MapPeriodVolumeEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/period-volumes").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapGet("", ListAsync).WithName("listPeriodVolumes");
        group.MapPost("", CreateAsync).WithName("createPeriodVolume").Accepts<PeriodVolumeRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getPeriodVolume");
        group.MapPost("/{id}/correct", CorrectAsync).WithName("correctPeriodVolume").Accepts<PeriodVolumeCorrectionRequest>("application/json");
        group.MapPost("/{id}/decide", DecideAsync).WithName("decidePeriodVolume").Accepts<ObservationDecisionRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, PeriodVolumeService service)
    {
        var (directory, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListAsync(directory, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, PeriodVolumeService service) =>
        Reply(http, await service.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, PeriodVolumeService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<PeriodVolumeRequest>(http);
        return Reply(http, await service.CreateAsync(Parse(request), CommandKey(http, request, fingerprint, canonical: true),
            http.RequestAborted), true);
    }

    private static async Task<IResult> CorrectAsync(HttpContext http, string id, PeriodVolumeService service,
        AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<PeriodVolumeCorrectionRequest>(http);
        return Reply(http, await service.CorrectAsync(ResourceId(id), ExpectedVersion(http), Parse(request.Replacement),
            BranchEndpoints.RequiredText(request.Reason, 500), CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted));
    }

    private static async Task<IResult> DecideAsync(HttpContext http, string id, PeriodVolumeService service,
        AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<ObservationDecisionRequest>(http);
        if (request.Decision is not ("confirm" or "reject")) throw InvalidRequest();
        return Reply(http, await service.DecideAsync(ResourceId(id), ExpectedVersion(http), request.Decision == "confirm",
            BranchEndpoints.RequiredText(request.Reason, 500), CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted));
    }

    private static PeriodVolumeInput Parse(PeriodVolumeRequest? request)
    {
        if (request is null || request.MeteringPointId == Guid.Empty || request.UnitId == Guid.Empty || request.Period is null
            || request.Estimated is null || request.ExternalIds is not { Length: <= 200 }) throw InvalidRequest();
        var from = Timestamp(request.Period.From);
        var to = Timestamp(request.Period.To);
        if (from >= to) throw new AccessCommandException("invalidMeteringData", "The direct-volume interval must be nonempty.");
        var external = request.ExternalIds.Select(x => new VolumeExternalId(
            BranchEndpoints.RequiredText(x?.Source, 80).Trim(), BranchEndpoints.RequiredText(x?.Value, 200).Trim())).ToArray();
        if (external.Distinct().Count() != external.Length) throw InvalidRequest();
        return new(request.MeteringPointId, request.UnitId, BranchEndpoints.RequiredText(request.TariffZone, 500),
            new Period(from, to), ReadQuantity(request.Volume), ParseSource(request.Source), request.Estimated.Value, Files(request.FileIds), external);
    }

    private static IResult Reply(HttpContext http, PeriodVolumeView volume, bool created = false)
    {
        http.Response.Headers.ETag = ETag(volume.Version);
        var response = Map(volume);
        return created ? Results.Created($"/api/v1/period-volumes/{volume.Id:D}", response) : Results.Ok(response);
    }

    private static PeriodVolumeResponse Map(PeriodVolumeView volume) => new(volume.Id, volume.Version.ToString(CultureInfo.InvariantCulture),
        volume.PointId, volume.Zone, new(volume.From, volume.To), volume.Volume.ToString("0.############", CultureInfo.InvariantCulture),
        volume.UnitId, SourceText(volume.Source), volume.Estimated, volume.FileIds,
        volume.ExternalIds.Select(x => new ExternalIdRequest(x.Source, x.Value)).ToArray(), volume.CreatedAt, volume.UpdatedAt, volume.Archived,
        StateText(volume.State), new(volume.Number, volume.SupersedesId, volume.Reason, volume.CreatedAt, volume.AuthorId));
}
