using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Energo.Application.Abstractions;
using Energo.Application.Modules.Access;
using Energo.Contracts;
using Energo.Domain.Modules.Access;
using Energo.Presentation.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Energo.Presentation.Endpoints;

public static class SessionEndpoints
{
    private const string SecureCookie = "__Host-energo-refresh";
    private const string LocalCookie = "energo-refresh-dev";

    public static void MapSessionEndpoints(this IEndpointRouteBuilder routes, IEnumerable<string> origins, bool development)
    {
        var allowedOrigins = origins.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var group = routes.MapGroup("/api/v1/auth").AllowAnonymous();
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            AddResponseHeaders(http);
            var origin = http.Request.Headers.Origin;
            if (origin.Count != 1 || !allowedOrigins.Contains(origin[0]!))
                return Problem(http, StatusCodes.Status403Forbidden, "permissionDenied", "Origin is not allowed.");
            if (!http.Request.IsHttps && !IsLocalHttp(http, development, origin[0]!))
                return Problem(http, StatusCodes.Status403Forbidden, "permissionDenied", "HTTPS is required.");
            return await next(context);
        });

        group.MapPost("/login", LoginAsync).WithName("login");
        group.MapPost("/refresh", RefreshAsync).WithName("refreshSession");
        group.MapPost("/logout", LogoutAsync).WithName("logout");
        routes.MapGet("/api/v1/me", GetMeAsync).RequireAuthorization().WithName("getMe");
    }

    private static async Task<IResult> GetMeAsync(HttpContext http, CurrentAccess access)
    {
        AddResponseHeaders(http);
        var profile = await access.GetAsync(http.RequestAborted);
        if (profile is null) return Problem(http, 401, "sessionExpired", "Session expired.");

        var grants = profile.Grants.Select(grant => new PermissionGrantResponse(grant.Permission,
            new(grant.Scope.Kind switch
            {
                ScopeKind.Network => "network",
                ScopeKind.Region => "region",
                ScopeKind.Branches => "branches",
                _ => throw new InvalidOperationException("Unknown scope kind.")
            }, grant.Scope.RegionId, grant.Scope.BranchIds.Order().ToArray()))).ToArray();
        var response = new MeResponse(MapUser(profile.User), grants);
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(response));
        http.Response.Headers.ETag = $"\"{Convert.ToHexString(hash)}\"";
        return Results.Ok(response);
    }

    private static async Task<IResult> LoginAsync(HttpContext http, SessionService service, SessionTokens tokens, IClock clock)
    {
        if (!http.Request.HasJsonContentType())
            return Problem(http, 400, "schemaValidationFailed", "Expected an application/json body.");

        LoginRequest? request;
        try
        {
            request = await http.Request.ReadFromJsonAsync<LoginRequest>(http.RequestAborted);
        }
        catch (JsonException)
        {
            return Problem(http, 400, "schemaValidationFailed", "Invalid login request.");
        }

        if (request?.Email is null || !new EmailAddressAttribute().IsValid(request.Email)
            || request.Password is not { Length: >= 1 and <= 128 })
            return Problem(http, 400, "schemaValidationFailed", "Invalid login request.");

        var address = http.Connection.RemoteIpAddress;
        if (address?.IsIPv4MappedToIPv6 == true) address = address.MapToIPv4();
        var result = await service.LoginAsync(request.Email, request.Password, address?.ToString() ?? "",
            http.RequestAborted);
        return Complete(http, result, tokens, clock);
    }

    private static async Task<IResult> RefreshAsync(HttpContext http, SessionService service, SessionTokens tokens, IClock clock)
    {
        if (CredentialsProblem(http, out var token, out var csrf) is { } invalid) return invalid;
        return Complete(http, await service.RefreshAsync(token!, csrf!, http.RequestAborted), tokens, clock);
    }

    private static async Task<IResult> LogoutAsync(HttpContext http, SessionService service)
    {
        if (CredentialsProblem(http, out var token, out var csrf) is { } invalid) return invalid;
        var outcome = await service.LogoutAsync(token!, csrf!, http.RequestAborted);
        if (outcome == SessionOutcome.InvalidCsrf)
            return Problem(http, 403, "permissionDenied", "Invalid CSRF token.");

        http.Response.Cookies.Delete(CookieName(http), CookieOptions(http));
        return outcome == SessionOutcome.Succeeded
            ? Results.NoContent()
            : Problem(http, 401, "sessionExpired", "Session expired.");
    }

    private static IResult? CredentialsProblem(HttpContext http, out string? token, out string? csrf)
    {
        token = http.Request.Cookies[CookieName(http)];
        var header = http.Request.Headers["X-CSRF-Token"];
        csrf = header.Count == 1 ? header[0] : null;
        if (csrf is not { Length: >= 1 and <= 500 })
            return Problem(http, 400, "schemaValidationFailed", "X-CSRF-Token is required.");
        if (token is not { Length: 64 })
            return Problem(http, 401, "sessionExpired", "Session expired.");
        return null;
    }

    private static IResult Complete(HttpContext http, SessionResult result, SessionTokens tokens, IClock clock)
    {
        if (result.Session is { } issued)
        {
            var accessToken = tokens.Issue(issued);
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(issued.CsrfToken));
            http.Response.Headers.ETag = $"\"{Convert.ToHexString(hash)}\"";
            var options = CookieOptions(http);
            options.Expires = issued.RefreshExpiresAt;
            http.Response.Cookies.Append(CookieName(http), issued.RefreshToken, options);
            return Results.Ok(new SessionResponse(accessToken, issued.AccessExpiresAt, issued.CsrfToken,
                MapUser(issued.User)));
        }

        return result.Outcome switch
        {
            SessionOutcome.RateLimited => TooManyAttempts(http, result.RetryAt!.Value, clock.UtcNow),
            SessionOutcome.InvalidCsrf => Problem(http, 403, "permissionDenied", "Invalid CSRF token."),
            SessionOutcome.Expired => Problem(http, 401, "sessionExpired", "Session expired."),
            _ => Problem(http, 401, "unauthenticated", "Invalid email or password.")
        };
    }

    private static SessionUserResponse MapUser(SessionUser user) =>
        new(user.Id, user.Version, user.DisplayName, user.Email, "human", true);

    private static IResult TooManyAttempts(HttpContext http, DateTimeOffset retryAt, DateTimeOffset now)
    {
        var seconds = Math.Max(1, (int)Math.Ceiling((retryAt - now).TotalSeconds));
        http.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        return Problem(http, 429, "rateLimitExceeded", "Too many login attempts.");
    }

    private static bool IsLocalHttp(HttpContext http, bool development, string origin) =>
        development && Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.Scheme == "http" && uri.IsLoopback
        && (http.Connection.RemoteIpAddress is { } address && IPAddress.IsLoopback(
            address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address));

    private static string CookieName(HttpContext http) => http.Request.IsHttps ? SecureCookie : LocalCookie;

    private static CookieOptions CookieOptions(HttpContext http) =>
        new() { HttpOnly = true, Secure = http.Request.IsHttps, SameSite = SameSiteMode.Strict, Path = "/" };

    private static void AddResponseHeaders(HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Trace-Id"] = http.TraceIdentifier;
    }

    private static IResult Problem(HttpContext http, int status, string code, string title) =>
        Results.Problem(statusCode: status, title: title,
            extensions: new Dictionary<string, object?> { ["code"] = code, ["traceId"] = http.TraceIdentifier });
}
