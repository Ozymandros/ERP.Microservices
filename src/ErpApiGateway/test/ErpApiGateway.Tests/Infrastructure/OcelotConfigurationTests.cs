using ErpApiGateway.Infrastructure;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace ErpApiGateway.Tests.Infrastructure;

public class OcelotConfigurationTests
{
    [Fact]
    public static void ApplyOcelotBaseUrlFromEnvironment_SetsFlattenedKeys()
    {
        var configuration = new ConfigurationManager();
        configuration["Ocelot:GlobalConfiguration:BaseUrl"] = "https://gateway.test/";

        OcelotConfiguration.ApplyOcelotBaseUrlFromEnvironment(configuration);

        configuration["GlobalConfiguration:BaseUrl"].Should().Be("https://gateway.test");
        configuration["Gateway:PublicBaseUrl"].Should().Be("https://gateway.test");
    }

    [Fact]
    public static void ApplyOcelotBaseUrlFromEnvironment_DoesNotOverrideExistingGatewayPublicBaseUrl()
    {
        var configuration = new ConfigurationManager();
        configuration["Ocelot:GlobalConfiguration:BaseUrl"] = "https://gateway.test";
        configuration["Gateway:PublicBaseUrl"] = "https://public.test";

        OcelotConfiguration.ApplyOcelotBaseUrlFromEnvironment(configuration);

        configuration["GlobalConfiguration:BaseUrl"].Should().Be("https://gateway.test");
        configuration["Gateway:PublicBaseUrl"].Should().Be("https://public.test");
    }

    [Fact]
    public static void ApplyOcelotBaseUrlFromEnvironment_NoOpWhenMissing()
    {
        var configuration = new ConfigurationManager();

        OcelotConfiguration.ApplyOcelotBaseUrlFromEnvironment(configuration);

        configuration["GlobalConfiguration:BaseUrl"].Should().BeNull();
    }

    [Fact]
    public static void ApplyOcelotBaseUrlFromEnvironment_PrefersEnvironmentVariable()
    {
        var configuration = new ConfigurationManager();
        configuration["Ocelot:GlobalConfiguration:BaseUrl"] = "https://from-config.test";
        var original = Environment.GetEnvironmentVariable("Ocelot__GlobalConfiguration__BaseUrl");

        try
        {
            Environment.SetEnvironmentVariable("Ocelot__GlobalConfiguration__BaseUrl", "https://from-env.test");
            OcelotConfiguration.ApplyOcelotBaseUrlFromEnvironment(configuration);
            configuration["GlobalConfiguration:BaseUrl"].Should().Be("https://from-env.test");
        }
        finally
        {
            Environment.SetEnvironmentVariable("Ocelot__GlobalConfiguration__BaseUrl", original);
        }
    }

    [Fact]
    public static void AddGatewayOcelotConfiguration_InDevelopment_MergesDevelopmentOverrides()
    {
        var outputDir = AppContext.BaseDirectory;
        var configuration = new ConfigurationManager();
        configuration.SetBasePath(outputDir);
        var environment = new TestHostEnvironment { EnvironmentName = Environments.Development };

        configuration.AddGatewayOcelotConfiguration(environment);

        configuration.GetSection("Routes").GetChildren().Should().NotBeEmpty();
        configuration["GlobalConfiguration:BaseUrl"].Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public static void AddGatewayOcelotConfiguration_LoadsJsonAndAppliesBaseUrl()
    {
        var outputDir = AppContext.BaseDirectory;
        var configuration = new ConfigurationManager();
        configuration.SetBasePath(outputDir);
        var environment = new TestHostEnvironment { EnvironmentName = Environments.Production };

        configuration.AddGatewayOcelotConfiguration(environment);

        configuration.GetSection("Routes").GetChildren().Should().NotBeEmpty();
    }
}

internal sealed class TestHostEnvironment : IHostEnvironment
{
    public string EnvironmentName { get; set; } = Environments.Production;
    public string ApplicationName { get; set; } = "ErpApiGateway.Tests";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}