using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Energo.Application.Modules.Customization;
using Energo.Contracts;
using Energo.Domain.Modules.Calculation;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

public static partial class UnitEndpoints
{
    public static void MapUnitEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/units").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapGet("", ListAsync).WithName("listUnits");
        group.MapPost("", CreateAsync).WithName("createUnit").Accepts<UnitRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getUnit");
        group.MapPost("/{id}/archive", ArchiveAsync).WithName("archiveUnit").Accepts<UserArchiveRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, UnitService service)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListAsync(filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, UnitService service) =>
        Reply(http, await service.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, UnitService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UnitRequest>(http);
        if (string.IsNullOrWhiteSpace(request.Code) || request.Code.EnumerateRunes().Count() > 500
            || string.IsNullOrWhiteSpace(request.Name) || request.Name.EnumerateRunes().Count() > 500
            || request.ToBaseFactor is not { Length: >= 1 and <= 28 } factorText || !DecimalPattern().IsMatch(factorText)
            || !decimal.TryParse(factorText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var factor))
            throw InvalidRequest();

        var dimension = request.Dimension switch
        {
            "energy" => Dimension.Energy, "volume" => Dimension.Volume, "area" => Dimension.Area,
            "people" => Dimension.Count, "currency" => Dimension.Currency, "custom" => Dimension.Custom,
            _ => throw InvalidRequest()
        };
        var unit = await service.CreateAsync(request.Code, request.Name, dimension, factor, CommandKey(http, request, fingerprint),
            http.RequestAborted);
        return Reply(http, unit, created: true);
    }

    private static async Task<IResult> ArchiveAsync(HttpContext http, string id, UnitService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.EnumerateRunes().Count() > 2000) throw InvalidRequest();
        var unit = await service.ArchiveAsync(ResourceId(id), ExpectedVersion(http), request.Reason,
            CommandKey(http, request, fingerprint), http.RequestAborted);
        return Reply(http, unit);
    }

    private static IResult Reply(HttpContext http, UnitView unit, bool created = false)
    {
        http.Response.Headers.ETag = ETag(unit.Version);
        var response = Map(unit);
        return created ? Results.Created($"/api/v1/units/{unit.Id:D}", response) : Results.Ok(response);
    }

    private static UnitResponse Map(UnitView unit)
    {
        var dimension = (Dimension)unit.Dimension switch
        {
            Dimension.Energy => "energy", Dimension.Volume => "volume", Dimension.Area => "area",
            Dimension.Count => "people", Dimension.Currency => "currency", Dimension.Custom => "custom",
            _ => throw new InvalidOperationException("Unknown unit dimension.")
        };
        return new(unit.Id, unit.Version.ToString(CultureInfo.InvariantCulture), unit.Code, unit.Name, dimension,
            unit.ToBaseFactor.ToString("0.############", CultureInfo.InvariantCulture), unit.CreatedAt, unit.UpdatedAt, unit.Archived);
    }

    [GeneratedRegex(@"\A(0|[1-9][0-9]{0,14})(\.[0-9]{1,12})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex DecimalPattern();
}
