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
using static Energo.Presentation.Endpoints.BranchHistoryEndpoints;

namespace Energo.Presentation.Endpoints;

public static class InstallationEndpoints
{
    public static void MapInstallationEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/installations").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapGet("", ListAsync).WithName("listInstallations");
        group.MapPost("", CreateAsync).WithName("createInstallation").Accepts<InstallationRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getInstallation");
        group.MapPost("/{id}/remove", RemoveAsync).WithName("removeInstallation").Accepts<RemoveInstallationRequest>("application/json");
        group.MapPost("/{id}/replace", ReplaceAsync).WithName("replaceInstallation").Accepts<ReplaceInstallationRequest>("application/json");
        group.MapPost("/{id}/register-events", RecordEventAsync).WithName("recordRegisterEvent")
            .Accepts<InstallationRegisterEventRequest>("application/json");
        group.MapPost("/{id}/coefficients", ChangeCoefficientAsync).WithName("changeCoefficient")
            .Accepts<InstallationCoefficientRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, InstallationService service)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListAsync(filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, InstallationService service) =>
        Reply(http, await service.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, InstallationService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<InstallationRequest>(http);
        var result = await service.CreateAsync(Read(request), CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, result, created: true);
    }

    private static async Task<IResult> RemoveAsync(HttpContext http, string id, InstallationService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<RemoveInstallationRequest>(http);
        var input = new RemovalInput(Timestamp(request.RemovedAt), Values(request.FinalValues), BranchEndpoints.RequiredText(request.Reason, 500));
        return Reply(http, await service.RemoveAsync(ResourceId(id), ExpectedVersion(http), input,
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted));
    }

    private static async Task<IResult> ReplaceAsync(HttpContext http, string id, InstallationService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<ReplaceInstallationRequest>(http);
        if (request.NewInstallation is null) throw InvalidRequest();
        var input = new RemovalInput(Timestamp(request.RemovedAt), Values(request.FinalValues), BranchEndpoints.RequiredText(request.Reason, 500));
        return Reply(http, await service.ReplaceAsync(ResourceId(id), ExpectedVersion(http), input, Read(request.NewInstallation),
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted));
    }

    private static async Task<IResult> RecordEventAsync(HttpContext http, string id, InstallationService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<InstallationRegisterEventRequest>(http);
        if (request.RegisterId == Guid.Empty || request.RolloverCount is not (>= 0 and <= 1000)) throw InvalidRequest();
        var kind = request.Kind switch
        {
            "reset" => RegisterEventKind.Reset,
            "rollover" => RegisterEventKind.Rollover,
            _ => throw InvalidRequest()
        };
        var input = new RegisterEventInput(request.RegisterId, Timestamp(request.OccurredAt), kind, NonNegative(request.Before),
            NonNegative(request.After), request.RolloverCount.Value, BranchEndpoints.RequiredText(request.Reason, 500));
        return Reply(http, await service.RecordEventAsync(ResourceId(id), ExpectedVersion(http), input,
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted));
    }

    private static async Task<IResult> ChangeCoefficientAsync(HttpContext http, string id, InstallationService service,
        AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<InstallationCoefficientRequest>(http);
        return Reply(http, await service.ChangeCoefficientAsync(ResourceId(id), ExpectedVersion(http), Timestamp(request.EffectiveAt),
            NonNegative(request.Coefficient), BranchEndpoints.RequiredText(request.Reason, 500),
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted));
    }

    private static InstallationInput Read(InstallationRequest request)
    {
        if (request.MeterId == Guid.Empty || request.MeteringPointId == Guid.Empty || request.Registers is not { Length: <= 16 } registers
            || registers.Any(x => x is null || x.Id == Guid.Empty || x.UnitId == Guid.Empty)
            || registers.DistinctBy(x => x.Id).Count() != registers.Length) throw InvalidRequest();
        return new(request.MeteringPointId, request.MeterId, Timestamp(request.InstalledAt), NonNegative(request.Coefficient),
            registers.Select(x => new InstalledRegisterView(x.Id, BranchEndpoints.RequiredText(x.Name, 500),
                BranchEndpoints.RequiredText(x.TariffZone, 40), x.UnitId, x.Modulus is null ? null : NonNegative(x.Modulus))).ToArray(),
            Values(request.InitialValues));
    }

    private static IReadOnlyDictionary<Guid, decimal> Values(RegisterValueRequest[]? values)
    {
        if (values is not { Length: <= 16 } || values.Any(x => x is null || x.RegisterId == Guid.Empty)
            || values.DistinctBy(x => x.RegisterId).Count() != values.Length) throw InvalidRequest();
        return values.ToDictionary(x => x.RegisterId, x => NonNegative(x.Value));
    }

    private static decimal NonNegative(string? value) =>
        FieldValueHttp.ReadDecimal(value) is var number && number >= 0 ? number : throw InvalidRequest();

    private static IResult Reply(HttpContext http, InstallationView item, bool created = false)
    {
        http.Response.Headers.ETag = ETag(item.Version);
        var result = Map(item);
        return created ? Results.Created($"/api/v1/installations/{item.Id:D}", result) : Results.Ok(result);
    }

    private static string Wire(decimal value) => value.ToString("0.############", CultureInfo.InvariantCulture);

    private static InstallationResponse Map(InstallationView item) =>
        new(item.Id, item.Version.ToString(CultureInfo.InvariantCulture), item.PointId, item.MeterId, item.InstalledAt, item.RemovedAt,
            Wire(item.Coefficient), item.Registers.Select(x => new InstalledRegisterResponse(x.Id, x.Name, x.Zone, x.UnitId,
                x.Modulus is { } modulus ? Wire(modulus) : null)).ToArray(),
            item.InitialValues.Select(x => new RegisterValueResponse(x.Key, Wire(x.Value))).ToArray(),
            item.CreatedAt, item.UpdatedAt, item.Archived);
}
