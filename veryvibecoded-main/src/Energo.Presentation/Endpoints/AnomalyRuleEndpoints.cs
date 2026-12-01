using System.Globalization;
using System.Text.Json;
using Energo.Application.Modules.Access;
using Energo.Application.Modules.Analytics;
using Energo.Contracts;
using Energo.Domain.Common;
using Energo.Domain.Modules.Analytics;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Energo.Presentation.Endpoints.AccessCommandHttp;

namespace Energo.Presentation.Endpoints;

public static class AnomalyRuleEndpoints
{
    public static void MapAnomalyRuleEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/anomaly-rules").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapGet("", ListAsync).WithName("listAnomalyRules");
        group.MapPost("", CreateAsync).WithName("createAnomalyRule").Accepts<AnomalyRuleRequest>("application/json");
        group.MapGet("/{id}", GetAsync).WithName("getAnomalyRule");
        group.MapPut("/{id}", UpdateAsync).WithName("updateAnomalyRule").Accepts<AnomalyRuleRequest>("application/json");
        group.MapPost("/{id}/archive", ArchiveAsync).WithName("archiveAnomalyRule").Accepts<UserArchiveRequest>("application/json");
    }

    private static async Task<IResult> ListAsync(HttpContext http, AnomalyRuleDirectory rules)
    {
        var (filters, cursor) = AccessDirectoryHttp.Parse(http.Request.Query);
        var page = await rules.ListAsync(filters, cursor, http.RequestAborted);
        return AccessDirectoryHttp.Reply(http, page.Items.Select(Map).ToArray(), page.NextCursor);
    }

    private static async Task<IResult> GetAsync(HttpContext http, string id, AnomalyRuleDirectory rules) =>
        Reply(http, await rules.GetAsync(ResourceId(id), http.RequestAborted));

    private static async Task<IResult> CreateAsync(HttpContext http, AnomalyRuleDirectory rules, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<AnomalyRuleRequest>(http);
        var result = await rules.CreateAsync(Parse(request), CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, result, created: true);
    }

    private static async Task<IResult> UpdateAsync(HttpContext http, string id, AnomalyRuleDirectory rules, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<AnomalyRuleRequest>(http);
        var result = await rules.UpdateAsync(ResourceId(id), ExpectedVersion(http), Parse(request),
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, result);
    }

    private static async Task<IResult> ArchiveAsync(HttpContext http, string id, AnomalyRuleDirectory rules, AccessCommandFingerprint fingerprint)
    {
        var request = await BodyAsync<UserArchiveRequest>(http);
        var result = await rules.ArchiveAsync(ResourceId(id), ExpectedVersion(http), BranchEndpoints.RequiredText(request.Reason, 2000),
            CommandKey(http, request, fingerprint, canonical: true), http.RequestAborted);
        return Reply(http, result);
    }

    private static AnomalyRuleSettings Parse(AnomalyRuleRequest request)
    {
        if (request.ResourceId == Guid.Empty || request.MinimumHistoryPeriods is not { } history || request.Enabled is not { } enabled)
            throw InvalidRequest();
        var kind = request.Kind switch
        {
            "spike" => AnomalyRuleKind.Spike,
            "peerDeviation" => AnomalyRuleKind.PeerDeviation,
            "missingData" => AnomalyRuleKind.MissingData,
            "verificationOverdue" => AnomalyRuleKind.VerificationOverdue,
            "budgetExceeded" => AnomalyRuleKind.BudgetExceeded,
            _ => throw InvalidRequest()
        };
        var name = BranchEndpoints.RequiredText(request.Name, 500);
        var scope = ParseScope(request.Scope);
        var threshold = ReadingEndpoints.ReadQuantity(request.Threshold);
        try { return new(name, kind, request.ResourceId, scope, threshold, history, enabled); }
        catch (DomainException exception) { throw new AccessCommandException("invalidAnomalyRule", exception.Message); }
    }

    private static IResult Reply(HttpContext http, AnomalyRuleView value, bool created = false)
    {
        http.Response.Headers.ETag = ETag(value.Version);
        var response = Map(value);
        return created ? Results.Created($"/api/v1/anomaly-rules/{value.Id:D}", response) : Results.Ok(response);
    }

    private static AnomalyRuleResponse Map(AnomalyRuleView value) => new(value.Id, value.Version.ToString(CultureInfo.InvariantCulture),
        value.Name, JsonNamingPolicy.CamelCase.ConvertName(value.Kind.ToString()), value.ResourceId,
        new(JsonNamingPolicy.CamelCase.ConvertName(value.ScopeKind.ToString()), value.RegionId, value.BranchIds),
        value.Threshold.ToString("0.############", CultureInfo.InvariantCulture), value.MinimumHistoryPeriods, value.Enabled,
        value.CreatedAt, value.UpdatedAt, value.Archived);
}
