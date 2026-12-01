using System.Globalization;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Metering;
using Energo.Contracts;
using Energo.Domain.Modules.Metering;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

public static class MeterEndpoints
{
    public static void MapMeterEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/meters").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapGet("", ListAsync).WithName("listMeters");
        group.MapPost("", CreateAsync).WithName("createMeter").Accepts<MeterRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getMeter");
        group.MapPost("/{id}/archive", ArchiveAsync).WithName("archiveMeter").Accepts<UserArchiveRequest>("application/json");
        group.MapGet("/{id}/verifications", ListVerificationsAsync).WithName("listVerifications");
        group.MapPost("/{id}/verifications", CreateVerificationAsync).WithName("createVerification")
            .Accepts<MeterVerificationRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, MeterService service)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListAsync(filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, MeterService service) =>
        Reply(http, await service.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, MeterService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<MeterRequest>(http);
        if (request.ResourceId == Guid.Empty || request.FileIds is not { Length: <= 200 } files
            || files.Contains(Guid.Empty) || files.Distinct().Count() != files.Length) throw InvalidRequest();
        var input = new MeterInput(BranchEndpoints.RequiredText(request.SerialNumber, 500),
            BranchEndpoints.RequiredText(request.Manufacturer, 500), BranchEndpoints.RequiredText(request.Model, 500),
            request.ResourceId, request.VerificationDueOn, files);
        var meter = await service.CreateAsync(input, CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, meter, created: true);
    }

    private static async Task<IResult> ArchiveAsync(HttpContext http, string id, MeterService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        var meter = await service.ArchiveAsync(ResourceId(id), ExpectedVersion(http), BranchEndpoints.RequiredText(request.Reason, 2000),
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, meter);
    }

    private static async Task<IResult> ListVerificationsAsync(HttpContext http, string id, MeterService service)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListVerificationsAsync(ResourceId(id), filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> CreateVerificationAsync(HttpContext http, string id, MeterService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<MeterVerificationRequest>(http);
        if (request.VerifiedOn is not { } verifiedOn || request.ValidUntil is not { } validUntil || request.CertificateFileId == Guid.Empty)
            throw InvalidRequest();
        var result = request.Result switch
        {
            "passed" => VerificationResult.Passed,
            "failed" => VerificationResult.Failed,
            _ => throw InvalidRequest()
        };
        var meterId = ResourceId(id);
        var input = new VerificationInput(verifiedOn, validUntil, result, request.CertificateFileId, BranchEndpoints.RequiredText(request.Reason, 500));
        var verification = await service.CreateVerificationAsync(meterId, ExpectedVersion(http), input,
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        http.Response.Headers.ETag = ETag(verification.Version);
        return Results.Created($"/api/v1/meters/{meterId:D}/verifications/{verification.Id:D}", Map(verification));
    }

    private static IResult Reply(HttpContext http, MeterView meter, bool created = false)
    {
        http.Response.Headers.ETag = ETag(meter.Version);
        var result = Map(meter);
        return created ? Results.Created($"/api/v1/meters/{meter.Id:D}", result) : Results.Ok(result);
    }

    private static MeterResponse Map(MeterView meter) =>
        new(meter.Id, meter.Version.ToString(CultureInfo.InvariantCulture), meter.SerialNumber, meter.Manufacturer, meter.Model,
            meter.ResourceId, meter.VerificationDueOn, meter.FileIds, meter.CreatedAt, meter.UpdatedAt, meter.Archived);

    private static MeterVerificationResponse Map(VerificationView verification) =>
        new(verification.Id, verification.Version.ToString(CultureInfo.InvariantCulture), verification.VerifiedOn,
            verification.ValidUntil, verification.Result == VerificationResult.Passed ? "passed" : "failed",
            verification.CertificateFileId, verification.Reason, verification.CreatedAt, verification.UpdatedAt, verification.Archived);
}
