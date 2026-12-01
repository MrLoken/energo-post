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

namespace Energo.Presentation.Endpoints;

public static class MeteringPointEndpoints
{
    public static void MapMeteringPointEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/metering-points").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapGet("", ListAsync).WithName("listMeteringPoints");
        group.MapPost("", CreateAsync).WithName("createMeteringPoint").Accepts<MeteringPointRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getMeteringPoint");
        group.MapPost("/{id}/archive", ArchiveAsync).WithName("archiveMeteringPoint").Accepts<UserArchiveRequest>("application/json");
        group.MapGet("/{id}/source-rules", ListSourcesAsync).WithName("listSourceRules");
        group.MapPost("/{id}/source-rules", CreateSourceAsync).WithName("createSourceRule").Accepts<SourceRuleRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, MeteringPointService service)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListAsync(filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, MeteringPointService service) =>
        Reply(http, await service.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, MeteringPointService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<MeteringPointRequest>(http);
        if (request.ResourceId == Guid.Empty || request.UnitId == Guid.Empty || request.ParentId == Guid.Empty
            || request.BranchIds is not { Length: <= 200 } branches
            || branches.Contains(Guid.Empty) || branches.Distinct().Count() != branches.Length)
            throw InvalidRequest();
        var purpose = request.AggregationRole switch
        {
            "independent" => PointPurpose.Independent,
            "control" => PointPurpose.ControlSubmeter,
            _ => throw InvalidRequest()
        };
        var input = new MeteringPointInput(BranchEndpoints.RequiredText(request.Name, 500), request.ResourceId, request.UnitId,
            branches, request.ParentId, purpose, ReadSource(request.PrimarySource), FieldValueHttp.Read(request.Fields));
        var point = await service.CreateAsync(input, CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, point, created: true);
    }

    private static async Task<IResult> ArchiveAsync(HttpContext http, string id, MeteringPointService service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        var point = await service.ArchiveAsync(ResourceId(id), ExpectedVersion(http), BranchEndpoints.RequiredText(request.Reason, 2000),
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, point);
    }

    private static async Task<IResult> ListSourcesAsync(HttpContext http, string id, MeteringPointService service)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListSourcesAsync(ResourceId(id), filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> CreateSourceAsync(HttpContext http, string id, MeteringPointService service,
        AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<SourceRuleRequest>(http);
        if (request.Period is null) throw InvalidRequest();
        var from = BranchHistoryEndpoints.Timestamp(request.Period.From);
        DateTimeOffset? to = request.Period.To is null ? null : BranchHistoryEndpoints.Timestamp(request.Period.To);
        if (to <= from) throw new AccessCommandException("invalidMeteringData", "A source period must be nonempty.");
        var pointId = ResourceId(id);
        var rule = await service.CreateSourceAsync(pointId, ExpectedVersion(http), new EffectivePeriod(from, to),
            ReadSource(request.Source), BranchEndpoints.RequiredText(request.Reason, 500), CommandKey(http, request, fingerprint, canonical: true),
            http.RequestAborted);
        http.Response.Headers.ETag = ETag(rule.Version);
        return Results.Created($"/api/v1/metering-points/{pointId:D}/source-rules/{rule.Id:D}", Map(rule));
    }

    private static IResult Reply(HttpContext http, MeteringPointView point, bool created = false)
    {
        http.Response.Headers.ETag = ETag(point.Version);
        var result = Map(point);
        return created ? Results.Created($"/api/v1/metering-points/{point.Id:D}", result) : Results.Ok(result);
    }

    private static MeteringPointResponse Map(MeteringPointView point) =>
        new(point.Id, point.Version.ToString(CultureInfo.InvariantCulture), point.Name, point.ResourceId, point.UnitId, point.BranchIds,
            point.ParentId, point.Purpose == PointPurpose.Independent ? "independent" : "control", WriteSource(point.PrimarySource),
            point.Fields.ToDictionary(x => x.Key, x => FieldValueHttp.Write(x.Value)), point.CreatedAt, point.UpdatedAt, point.Archived);

    private static SourceRuleResponse Map(SourceRuleView rule) =>
        new(rule.Id, rule.Version.ToString(CultureInfo.InvariantCulture), new(rule.From, rule.To), WriteSource(rule.Source),
            rule.Reason, rule.CreatedAt, rule.UpdatedAt, rule.Archived);

    private static PrimarySource ReadSource(string? source) => source switch
    {
        "registers" => PrimarySource.CumulativeReadings,
        "periodVolumes" => PrimarySource.PeriodVolumes,
        _ => throw InvalidRequest()
    };

    private static string WriteSource(PrimarySource source) =>
        source == PrimarySource.CumulativeReadings ? "registers" : "periodVolumes";
}
