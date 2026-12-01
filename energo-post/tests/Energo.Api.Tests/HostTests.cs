using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;
namespace Energo.Api.Tests;
public sealed class HostTests
{
    private sealed class Factory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder
            .UseSetting("ConnectionStrings:Database", "Host=127.0.0.1;Port=1;Database=test;Username=test;Timeout=1")
            .UseSetting("Jwt:SigningKey", "test-only-signing-key-at-least-thirty-two-bytes")
            .UseSetting("Auth:AllowedOrigins:0", "https://energo.example.test")
            .UseEnvironment("Testing");
    }
    [Fact] public async Task Live_does_not_require_database_or_authentication()
    {
        await using var factory = new Factory();
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
    }
    [Fact] public async Task Ready_fails_when_database_is_unavailable()
    {
        await using var factory = new Factory();
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health/ready")).StatusCode);
    }
    [Fact] public async Task Serves_the_authoritative_contract()
    {
        await using var factory = new Factory();
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var contract = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("3.1.1", contract.RootElement.GetProperty("openapi").GetString());

        var jobResult = contract.RootElement.GetProperty("paths").GetProperty("/jobs/{id}/result").GetProperty("get");
        Assert.Contains("jobNotReady", jobResult.GetProperty("description").GetString());
        Assert.Equal("#/components/responses/Error409",
            jobResult.GetProperty("responses").GetProperty("409").GetProperty("$ref").GetString());
    }

    [Fact]
    public async Task Login_rejects_unknown_properties_as_a_contract_error()
    {
        await using var factory = new Factory();
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://energo.example.test") });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = new StringContent(
                """{"email":"employee@example.test","password":"sample-password","unexpected":true}""",
                Encoding.UTF8,
                "application/json")
        };
        request.Headers.Add("Origin", "https://energo.example.test");

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("schemaValidationFailed", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Me_requires_an_authenticated_session()
    {
        await using var factory = new Factory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/api/v1/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("unauthenticated", problem.RootElement.GetProperty("code").GetString());
    }

}
