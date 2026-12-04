using ErpApiGateway.Infrastructure;
using FluentAssertions;
using Microsoft.Extensions.Configuration;

namespace ErpApiGateway.Tests.Infrastructure;

public class GatewayScalarEndpointDiscoveryTests
{
    [Fact]
    public static void DiscoverOpenApiRoutes_ReturnsOnlyOpenApiV1Templates()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Routes:0:UpstreamPathTemplate"] = "/auth/openapi/v1.json",
                ["Routes:1:UpstreamPathTemplate"] = "/auth/api/{everything}",
                ["Routes:2:UpstreamPathTemplate"] = "/inventory/openapi/v1.json",
            })
            .Build();

        var endpoints = GatewayScalarEndpointDiscovery.DiscoverOpenApiRoutes(configuration);

        endpoints.Should().HaveCount(2);
        endpoints[0].UpstreamPath.Should().Be("/auth/openapi/v1.json");
        endpoints[0].ServiceDisplayName.Should().Be("Auth Service");
        endpoints[1].UpstreamPath.Should().Be("/inventory/openapi/v1.json");
        endpoints[1].ServiceDisplayName.Should().Be("Inventory Service");
    }

    [Fact]
    public static void DiscoverOpenApiRoutes_ReturnsEmpty_WhenNoMatchingRoutes()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Routes:0:UpstreamPathTemplate"] = "/auth/api/users",
            })
            .Build();

        GatewayScalarEndpointDiscovery.DiscoverOpenApiRoutes(configuration).Should().BeEmpty();
    }
}