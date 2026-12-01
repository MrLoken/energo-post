using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Energo.Presentation.Endpoints;
public static class OperationalEndpoints
{
    public static IEndpointRouteBuilder MapOperationalEndpoints(this IEndpointRouteBuilder routes, string contractPath)
    {
        routes.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        routes.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") }).AllowAnonymous();
        routes.MapGet("/openapi/v1.json", () => Results.File(contractPath, "application/json")).AllowAnonymous();
        routes.MapGet("/", () => Results.Ok(new { service = "Energo API", implementation = "scaffold", contract = "/openapi/v1.json" })).AllowAnonymous();
        return routes;
    }
}
