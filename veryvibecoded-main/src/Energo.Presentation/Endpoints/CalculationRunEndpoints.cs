using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Calculation;
using Energo.Contracts;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;
using static Energo.Presentation.Endpoints.BranchHistoryEndpoints;

namespace Energo.Presentation.Endpoints;

public static class CalculationRunEndpoints
{
    public static void MapCalculationRunEndpoints(this IEndpointRouteBuilder routes)
    {
        var calculations = routes.MapGroup("/api/v1/calculation-runs").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        calculations.MapPost("", StartAsync).WithName("startCalculation").Accepts<CalculationStartRequest>("application/json");
        var jobs = routes.MapGroup("/api/v1/jobs").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        jobs.MapGet("", ListAsync).WithName("listJobs");
        jobs.MapGet("/{id}", GetAsync).WithName("getJob");
        jobs.MapGet("/{id}/result", ResultAsync).WithName("getJobResult");
        jobs.MapPost("/{id}/cancel", CancelAsync).WithName("cancelJob").Accepts<UserArchiveRequest>("application/json");
        var lines = routes.MapGroup("/api/v1/consumption-lines").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        lines.MapGet("", ConsumptionAsync).WithName("listConsumptionLines");
    }

    private static async Task<IResult> StartAsync(HttpContext http, CalculationRuns service, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<CalculationStartRequest>(http);
        if (request.Period is null || request.BranchIds is not { Length: <= 200 } branches
            || branches.Contains(Guid.Empty) || branches.Distinct().Count() != branches.Length)
            throw InvalidRequest();
        var from = Timestamp(request.Period.From);
        var to = Timestamp(request.Period.To);
        if (from >= to)
            throw new AccessCommandException("invalidMeteringData", "The calculation period must be nonempty.");
        var reason = BranchEndpoints.RequiredText(request.Reason, 500);
        var job = await service.StartAsync(new(branches, new(from, to), reason),
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        http.Response.Headers.ETag = ETag(job.Version);
        return Results.Accepted($"/api/v1/jobs/{job.Id:D}", Map(http, job));
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, CalculationRuns service) =>
        Reply(http, await service.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> ListAsync(HttpContext http, CalculationRuns service)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await service.ListAsync(filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(job => Map(http, job)).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> ConsumptionAsync(HttpContext http, PublishedConsumption service)
    {
        var query = http.Request.Query;
        var (directory, cursor) = AccessDirectoryHttp.Parse(query, "from", "to", "inputVersion", "meteringPointId", "resourceId");
        DateTimeOffset? from = AccessDirectoryHttp.Value(query, "from") is { } start ? Timestamp(start) : null;
        DateTimeOffset? to = AccessDirectoryHttp.Value(query, "to") is { } end ? Timestamp(end) : null;
        var inputVersion = AccessDirectoryHttp.Value(query, "inputVersion");
        if (from >= to || inputVersion is { Length: < 1 or > 500 }) throw InvalidRequest();
        var filters = new ConsumptionFilters(directory, from, to, inputVersion, AccessDirectoryHttp.FilterId(query, "meteringPointId"),
            AccessDirectoryHttp.FilterId(query, "resourceId"));
        var page = await service.ListAsync(filters, cursor, http.RequestAborted);
        var items = page.Items.Select(row => new
        {
            row.Id, meteringPointId = row.PointId, row.BranchId, period = new { row.From, row.To }, row.ResourceId, row.Zone,
            volume = Decimal(row.Volume), row.UnitId, cost = new
            {
                currency = "RUB", net = row.Net is { } net ? Decimal(net) : null, vat = row.Vat is { } vat ? Decimal(vat) : null,
                gross = row.Net is { } n && row.Vat is { } v ? Decimal(n + v) : null
            },
            row.TariffId, sourceObservationIds = row.ObservationIds.Take(200).ToArray(), row.AllocationRuleId,
            quality = Quality(new(1, row.EstimatedShare, row.Net is null ? ["missingTariff"] : [],
                row.InputVersion, CalculationAnalysis.Algorithm, row.PublishedAt, row.State))
        }).ToArray();
        return AccessDirectoryHttp.Reply(http, items, page.NextCursor);
    }

    private static async Task<IResult> ResultAsync(HttpContext http, string id, CalculationRuns service)
    {
        var result = await service.GetResultAsync(ResourceId(id), http.RequestAborted);
        var response = new
        {
            kind = "calculation",
            value = new
            {
                rows = result.Rows.Select(row => new
                {
                    row.BranchId, row.RegionId, row.ResourceId, period = new { row.From, row.To },
                    consumption = Metric(row.Consumption), cost = Metric(row.Cost), perSquareMeter = Metric(row.PerSquareMeter),
                    perVisitor = Metric(row.PerVisitor), absoluteChange = Metric(row.AbsoluteChange),
                    percentChange = Metric(row.PercentChange), peerGroupId = (string?)null
                }).ToArray(),
                quality = Quality(result.Quality), result.Warnings
            }
        };
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(response));
        http.Response.Headers.ETag = $"\"{Convert.ToHexString(hash)}\"";
        return Results.Ok(response);
    }

    internal static object Quality(CalculationQuality quality) => new
    {
        coverage = Decimal(quality.Coverage), estimatedShare = Decimal(quality.EstimatedShare),
        quality.MissingReasons, quality.InputVersion, quality.AlgorithmVersion, quality.CalculatedAt, quality.State
    };

    internal static string Decimal(decimal value) => value.ToString("0.############", CultureInfo.InvariantCulture);

    internal static object Metric(CalculatedMetric metric) => new
    {
        value = metric.Value is { } value ? Decimal(value) : null, metric.Unit, metric.Reason, quality = Quality(metric.Quality)
    };

    private static async Task<IResult> CancelAsync(HttpContext http, string id, CalculationRuns service,
        AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        return Reply(http, await service.CancelAsync(ResourceId(id), ExpectedVersion(http), BranchEndpoints.RequiredText(request.Reason, 500),
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted));
    }

    private static IResult Reply(HttpContext http, CalculationJobView job)
    {
        http.Response.Headers.ETag = ETag(job.Version);
        return Results.Ok(Map(http, job));
    }

    private static CalculationJobResponse Map(HttpContext http, CalculationJobView job)
    {
        var failure = job.ErrorCode is { } code ? new CalculationJobProblem("about:blank", "Calculation failed.",
            code == "permissionDenied" ? StatusCodes.Status403Forbidden : StatusCodes.Status409Conflict, code, http.TraceIdentifier) : null;
        return new(job.Id, job.Version.ToString(CultureInfo.InvariantCulture), "calculation", job.State.ToString().ToLowerInvariant(),
            job.Progress, job.Cancellable, null, job.ResultId, job.ResultId is null ? null : "calculation",
            failure, job.CreatedAt, job.CompletedAt);
    }
}
