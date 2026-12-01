using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Energo.Application.Abstractions;
using Energo.Contracts;
using Energo.Domain.Modules.Access;
using Energo.Persistence.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Energo.Api.Tests;

[Collection("PostgreSQL")]
public sealed class SessionHttpTests(PostgreSqlFixture fixture)
{
    private const string Origin = "https://energo.example.test";
    private const string Password = "Synthetic-test-password-2026";

    private sealed class Factory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder
            .UseEnvironment("Testing")
            .UseSetting("ConnectionStrings:Database", Environment.GetEnvironmentVariable("ENERGO_TEST_DATABASE"))
            .UseSetting("Jwt:SigningKey", "synthetic-session-test-signing-key-at-least-32-bytes")
            .UseSetting("Auth:AllowedOrigins:0", Origin);
    }

    private async Task<(Guid Id, string Email)> Prepare()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var id = Guid.NewGuid();
        var email = $"{id:N}@example.invalid";
        var user = new AppUser { Id = id, UserName = email, Email = email, DisplayName = "Synthetic session user" };
        Assert.True((await users.CreateAsync(user, Password)).Succeeded);
        scope.ServiceProvider.GetRequiredService<IAggregateRepository<RoleAssignment>>()
            .Add(new(Guid.NewGuid(), id, Role.Employee, AccessScope.Network()),
                new(id, DateTimeOffset.UtcNow, 1, "Synthetic session role"));
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync();
        return (id, email);
    }

    private static HttpClient Client(Factory factory) => factory.CreateClient(new()
        { BaseAddress = new Uri(Origin), HandleCookies = false });

    private static async Task<(SessionResponse Session, string Cookie)> Login(HttpClient client, string email)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
            { Content = JsonContent.Create(new { email, password = Password }) };
        request.Headers.Add("Origin", Origin);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("__Host-energo-refresh=", cookie);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        return ((await response.Content.ReadFromJsonAsync<SessionResponse>())!, cookie.Split(';')[0]);
    }

    private static async Task<HttpStatusCode> Me(HttpClient client, string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private static Task<HttpResponseMessage> Change(HttpClient client, string operation, string cookie, string csrf)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/" + operation);
        request.Headers.Add("Origin", Origin);
        request.Headers.Add("Cookie", cookie);
        request.Headers.Add("X-CSRF-Token", csrf);
        return client.SendAsync(request);
    }

    [PostgreSqlFact]
    public async Task Real_login_rotation_and_refresh_replay_revoke_the_entire_session_family()
    {
        var user = await Prepare();
        await using var factory = new Factory();
        using var client = Client(factory);
        var first = await Login(client, user.Email);
        Assert.Equal(user.Id, first.Session.User.Id);
        Assert.Equal(HttpStatusCode.OK, await Me(client, first.Session.AccessToken));

        using var invalidCsrf = await Change(client, "refresh", first.Cookie, "incorrect-csrf");
        Assert.Equal(HttpStatusCode.Forbidden, invalidCsrf.StatusCode);
        using var refresh = await Change(client, "refresh", first.Cookie, first.Session.CsrfToken);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var next = (await refresh.Content.ReadFromJsonAsync<SessionResponse>())!;
        Assert.NotEqual(first.Session.CsrfToken, next.CsrfToken);
        Assert.Equal(HttpStatusCode.OK, await Me(client, next.AccessToken));

        using var replay = await Change(client, "refresh", first.Cookie, first.Session.CsrfToken);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await Me(client, first.Session.AccessToken));
        Assert.Equal(HttpStatusCode.Unauthorized, await Me(client, next.AccessToken));
    }

    [PostgreSqlFact]
    public async Task Logout_and_security_stamp_changes_invalidate_real_jwts()
    {
        var user = await Prepare();
        await using var factory = new Factory();
        using var client = Client(factory);
        var first = await Login(client, user.Email);
        using var logout = await Change(client, "logout", first.Cookie, first.Session.CsrfToken);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await Me(client, first.Session.AccessToken));

        var second = await Login(client, user.Email);
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var account = (await users.FindByIdAsync(user.Id.ToString()))!;
            Assert.True((await users.UpdateSecurityStampAsync(account)).Succeeded);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, await Me(client, second.Session.AccessToken));
        using var refresh = await Change(client, "refresh", second.Cookie, second.Session.CsrfToken);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [PostgreSqlFact]
    public async Task Login_rejects_an_untrusted_origin_and_a_wrong_password()
    {
        var user = await Prepare();
        await using var factory = new Factory();
        using var client = Client(factory);
        using var denied = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
            { Content = JsonContent.Create(new { email = user.Email, password = Password }) };
        denied.Headers.Add("Origin", "https://untrusted.example.test");
        using var deniedResponse = await client.SendAsync(denied);
        Assert.Equal(HttpStatusCode.Forbidden, deniedResponse.StatusCode);
        using var invalid = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
            { Content = JsonContent.Create(new { email = user.Email, password = "wrong-password" }) };
        invalid.Headers.Add("Origin", Origin);
        using var invalidResponse = await client.SendAsync(invalid);
        Assert.Equal(HttpStatusCode.Unauthorized, invalidResponse.StatusCode);
        Assert.False(invalidResponse.Headers.Contains("Set-Cookie"));
    }
}
