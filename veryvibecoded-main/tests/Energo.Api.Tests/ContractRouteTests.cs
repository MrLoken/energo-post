using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Energo.Api.Tests;

public sealed class ContractRouteTests
{
    private sealed class Factory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder
            .UseEnvironment("Testing")
            .UseSetting("ConnectionStrings:Database", "Host=127.0.0.1;Port=1;Database=test;Username=test;Timeout=1")
            .UseSetting("Jwt:SigningKey", "synthetic-contract-test-signing-key-at-least-32-bytes");
    }

    [Fact]
    public async Task Every_implemented_named_operation_uses_the_contract_route_and_http_method()
    {
        await using var factory = new Factory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();
        using var contract = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var operations = contract.RootElement.GetProperty("paths").EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject()
                .Where(method => method.Value.ValueKind == JsonValueKind.Object && method.Value.TryGetProperty("operationId", out _))
                .Select(method => (Id: method.Value.GetProperty("operationId").GetString()!, Path: "/api/v1" + path.Name, Method: method.Name.ToUpperInvariant())))
            .ToDictionary(operation => operation.Id);
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>() is not null).ToArray();
        Assert.NotEmpty(endpoints);
        foreach (var endpoint in endpoints)
        {
            var name = endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName!;
            Assert.True(operations.TryGetValue(name, out var operation), $"Unknown operation: {name}");
            Assert.Equal(operation.Path.TrimEnd('/'), endpoint.RoutePattern.RawText?.TrimEnd('/'));
            Assert.Equal(operation.Method, Assert.Single(endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods));
        }
    }
}
