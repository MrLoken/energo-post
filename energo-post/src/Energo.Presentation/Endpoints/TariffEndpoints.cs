using System.Globalization;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Calculation;
using Energo.Contracts;
using Energo.Domain.Modules.Calculation;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

public static class TariffEndpoints
{
    public static void MapTariffEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/tariffs").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapGet("", ListAsync).WithName("listTariffs");
        group.MapPost("", CreateAsync).WithName("createTariff").Accepts<TariffRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getTariff");
        group.MapPost("/{id}/archive", ArchiveAsync).WithName("archiveTariff").Accepts<UserArchiveRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, TariffService service)
    {
        var (directory, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListAsync(directory, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, TariffService service) =>
        Reply(http, await service.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, TariffService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<TariffRequest>(http);
        if (request.UnitId == Guid.Empty || request.ResourceId == Guid.Empty || request.Currency != "RUB") throw InvalidRequest();
        var mode = request.VatMode switch
        {
            "included" => VatMode.Included,
            "excluded" => VatMode.Excluded,
            "exempt" => VatMode.Exempt,
            _ => throw InvalidRequest()
        };
        var input = new TariffInput(BranchEndpoints.RequiredText(request.Name, 500), request.ResourceId, request.UnitId,
            BranchEndpoints.RequiredText(request.Zone, 500), ReadingEndpoints.ReadQuantity(request.Rate), mode,
            ReadingEndpoints.ReadQuantity(request.VatRate));
        return Reply(http, await service.CreateAsync(input, CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted), true);
    }

    private static async Task<IResult> ArchiveAsync(HttpContext http, string id, TariffService service,
        AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        return Reply(http, await service.ArchiveAsync(ResourceId(id), ExpectedVersion(http),
            BranchEndpoints.RequiredText(request.Reason, 2000), CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted));
    }

    private static IResult Reply(HttpContext http, TariffView tariff, bool created = false)
    {
        http.Response.Headers.ETag = ETag(tariff.Version);
        var response = Map(tariff);
        return created ? Results.Created($"/api/v1/tariffs/{tariff.Id:D}", response) : Results.Ok(response);
    }

    private static TariffResponse Map(TariffView tariff) => new(tariff.Id, tariff.Version.ToString(CultureInfo.InvariantCulture),
        tariff.Name, tariff.ResourceId, tariff.UnitId, tariff.Zone, tariff.Rate.ToString("0.############", CultureInfo.InvariantCulture),
        "RUB", (VatMode)tariff.VatMode switch
        {
            VatMode.Included => "included",
            VatMode.Excluded => "excluded",
            VatMode.Exempt => "exempt",
            _ => throw new InvalidOperationException("Unknown VAT mode.")
        }, tariff.VatRate.ToString("0.############", CultureInfo.InvariantCulture), tariff.CreatedAt, tariff.UpdatedAt, tariff.Archived);
}
