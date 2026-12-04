using ErpApiGateway.Infrastructure;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace ErpApiGateway.Tests.Infrastructure;

public class GatewayUrlResolverTests
{
    [Fact]
    public static void GetPublicBaseUrl_WhenGatewayPublicBaseUrlConfigured_ReturnsTrimmedValue()
    {
        var context = new DefaultHttpContext();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Gateway:PublicBaseUrl"] = "https://api.example.com/",
            })
            .Build();

        var result = GatewayUrlResolver.GetPublicBaseUrl(context, configuration);

        result.Should().Be("https://api.example.com");
    }

    [Fact]
    public static void GetPublicBaseUrl_WhenLoopbackRequestAndOcelotBaseConfigured_PrefersOcelotBase()
    {
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString("localhost", 5000);
        context.Request.Scheme = "http";

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["GlobalConfiguration:BaseUrl"] = "https://codespaces.example.dev",
            })
            .Build();

        var result = GatewayUrlResolver.GetPublicBaseUrl(context, configuration);

        result.Should().Be("https://codespaces.example.dev");
    }

    [Fact]
    public static void GetPublicBaseUrl_WhenNoOverrides_UsesRequestSchemeHostAndPathBase()
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https";
        context.Request.Host = new HostString("gateway.internal");
        context.Request.PathBase = "/erp";

        var configuration = new ConfigurationBuilder().Build();

        var result = GatewayUrlResolver.GetPublicBaseUrl(context, configuration);

        result.Should().Be("https://gateway.internal/erp");
    }
}