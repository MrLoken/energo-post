using System.Globalization;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Calculation;
using Energo.Contracts;
using Energo.Domain.Common;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;
using static Energo.Presentation.Endpoints.BranchHistoryEndpoints;

namespace Energo.Presentation.Endpoints;

public static class TariffAssignmentEndpoints
{
    public static void MapTariffAssignmentEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/tariff-assignments").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapGet("", ListAsync).WithName("listTariffAssignments");
        group.MapPost("", CreateAsync).WithName("createTariffAssignment").Accepts<TariffAssignmentRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getTariffAssignment");
        group.MapPost("/{id}/archive", ArchiveAsync).WithName("archiveTariffAssignment").Accepts<UserArchiveRequest>("application/json");
        group.MapPost("/{id}/correct", CorrectAsync).WithName("correctTariffAssignment").Accepts<TariffAssignmentCorrectionRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, TariffAssignmentService service)
    {
        var (directory, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListAsync(directory, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, TariffAssignmentService service) =>
        Reply(http, await service.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, TariffAssignmentService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<TariffAssignmentRequest>(http);
        return Reply(http, await service.CreateAsync(Parse(request), CommandKey(http, request, fingerprint, canonical: true),
            http.RequestAborted), true);
    }

    private static async Task<IResult> CorrectAsync(HttpContext http, string id, TariffAssignmentService service,
        AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<TariffAssignmentCorrectionRequest>(http);
        return Reply(http, await service.CorrectAsync(ResourceId(id), ExpectedVersion(http), Parse(request.Replacement),
            BranchEndpoints.RequiredText(request.Reason, 500), CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted));
    }

    private static async Task<IResult> ArchiveAsync(HttpContext http, string id, TariffAssignmentService service,
        AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        return Reply(http, await service.ArchiveAsync(ResourceId(id), ExpectedVersion(http),
            BranchEndpoints.RequiredText(request.Reason, 2000), CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted));
    }

    private static TariffAssignmentInput Parse(TariffAssignmentRequest? request)
    {
        if (request is null || request.MeteringPointId == Guid.Empty || request.TariffId == Guid.Empty || request.Period is null)
            throw InvalidRequest();
        var from = Timestamp(request.Period.From);
        DateTimeOffset? to = request.Period.To is { } end ? Timestamp(end) : null;
        if (to <= from) throw new AccessCommandException("invalidMeteringData", "The tariff assignment period must be nonempty.");
        return new(request.MeteringPointId, request.TariffId, new EffectivePeriod(from, to),
            BranchEndpoints.RequiredText(request.Reason, 500));
    }

    private static IResult Reply(HttpContext http, TariffAssignmentView assignment, bool created = false)
    {
        http.Response.Headers.ETag = ETag(assignment.Version);
        var response = Map(assignment);
        return created ? Results.Created($"/api/v1/tariff-assignments/{assignment.Id:D}", response) : Results.Ok(response);
    }

    private static TariffAssignmentResponse Map(TariffAssignmentView value) => new(value.Id, value.Version.ToString(CultureInfo.InvariantCulture),
        value.PointId, value.TariffId, new(value.From, value.To), value.Reason, value.CreatedAt, value.UpdatedAt, value.Archived);
}
