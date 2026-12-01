using System.Security.Cryptography;
using System.Text.Json;
using Energo.Application.Modules.Exchange;
using Energo.Contracts;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Energo.Presentation.Endpoints;

public static class CapabilityEndpoints
{
    public static void MapCapabilityEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/capabilities").RequireAuthorization().WithAccessCommandErrors()
            .WithMetadata(new IntegrationAuthentication());
        group.MapGet("", ListAsync).WithName("getCapabilities");
    }

    private static async Task<IResult> ListAsync(HttpContext http, Capabilities capabilities)
    {
        var statuses = await capabilities.ListAsync(http.RequestAborted);
        var items = statuses.Select(x => new CapabilityResponse(JsonNamingPolicy.CamelCase.ConvertName(x.Code.ToString()),
            x.Enabled, x.Available, x.Reason, x.Provider?.ToString().ToLowerInvariant())).ToArray();
        var response = new { items };
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(response)));
        http.Response.Headers.ETag = $"\"{hash}\"";
        return Results.Ok(response);
    }
}
