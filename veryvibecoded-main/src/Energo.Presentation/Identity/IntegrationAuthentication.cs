using System.Security.Claims;
using Energo.Application.Modules.Access;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Energo.Presentation.Identity;

internal sealed class IntegrationAuthentication
{
    internal const string TokenIdClaim = "energo_integration_id";

    internal static async Task ReceiveAsync(MessageReceivedContext context)
    {
        var authorization = context.Request.Headers.Authorization;
        if (authorization.Count != 1 || authorization[0] is not { } header
            || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return;
        var secret = header[7..].Trim();
        if (!secret.StartsWith(IntegrationTokens.Prefix, StringComparison.Ordinal)) return;

        if (context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<IntegrationAuthentication>() is null)
        {
            context.Fail("Integration tokens are not accepted here.");
            return;
        }

        var token = await context.HttpContext.RequestServices.GetRequiredService<IntegrationTokens>()
            .AuthenticateAsync(secret, context.HttpContext.RequestAborted);
        if (token is null)
        {
            context.Fail("Invalid integration token.");
            return;
        }
        context.Principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, token.SubjectId.ToString("D")),
            new Claim(TokenIdClaim, token.Id.ToString("D"))
        ], "IntegrationToken"));
        context.Success();
    }
}
