using System.Globalization;
using System.Text.Json;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Analytics;
using Energo.Application.Modules.Calculation;
using Energo.Contracts;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

public static class AnomalyEndpoints
{
    public static void MapAnomalyEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/anomalies").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapGet("", ListAsync).WithName("listAnomalies");
        group.MapGet("/{id}", GetAsync).WithName("getAnomaly");
        group.MapPost("/{id}/acknowledge", AcknowledgeAsync).WithName("acknowledgeAnomaly").Accepts<UserArchiveRequest>("application/json");
        group.MapPost("/{id}/resolve", ResolveAsync).WithName("resolveAnomaly").Accepts<UserArchiveRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, AnomalyJournal journal)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await journal.ListAsync(filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, AnomalyJournal journal) =>
        Reply(http, await journal.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> AcknowledgeAsync(HttpContext http, string id, AnomalyJournal journal, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        var result = await journal.AcknowledgeAsync(ResourceId(id), ExpectedVersion(http), BranchEndpoints.RequiredText(request.Reason, 2000),
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, result);
    }

    private static async Task<IResult> ResolveAsync(HttpContext http, string id, AnomalyJournal journal, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        var result = await journal.ResolveAsync(ResourceId(id), ExpectedVersion(http), BranchEndpoints.RequiredText(request.Reason, 2000),
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, result);
    }

    private static IResult Reply(HttpContext http, AnomalyView anomaly)
    {
        http.Response.Headers.ETag = ETag(anomaly.Version);
        return Results.Ok(Map(anomaly));
    }

    private static object Map(AnomalyView anomaly)
    {
        var metric = anomaly.Metric;
        var quality = new CalculationQuality(metric.Coverage, metric.EstimatedShare, metric.MissingReasons, metric.InputVersion,
            metric.AlgorithmVersion, metric.CalculatedAt);
        return new
        {
            anomaly.Id, version = anomaly.Version.ToString(CultureInfo.InvariantCulture), anomaly.BranchId, anomaly.Kind,
            period = new { anomaly.From, anomaly.To }, severity = JsonNamingPolicy.CamelCase.ConvertName(anomaly.Severity.ToString()),
            anomaly.Explanation, metric = CalculationRunEndpoints.Metric(new(metric.Value, metric.Unit, metric.Reason, quality)),
            status = JsonNamingPolicy.CamelCase.ConvertName(anomaly.Status.ToString()), anomaly.RuleId
        };
    }
}
