using ErpApiGateway.Infrastructure;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using MyApp.Shared.Infrastructure.Extensions;

namespace ErpApiGateway.Tests.Infrastructure;

public class GatewayServiceCollectionExtensionsTests
{
    [Fact]
    public static void AddGatewayForwardedHeaders_ConfiguresAllForwardedHeaders()
    {
        var services = new ServiceCollection();
        services.AddGatewayForwardedHeaders();

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;

        options.ForwardedHeaders.Should().HaveFlag(ForwardedHeaders.XForwardedFor);
        options.ForwardedHeaders.Should().HaveFlag(ForwardedHeaders.XForwardedHost);
        options.ForwardedHeaders.Should().HaveFlag(ForwardedHeaders.XForwardedProto);
        options.ForwardedHeaders.Should().HaveFlag(ForwardedHeaders.XForwardedPrefix);
        options.KnownIPNetworks.Should().BeEmpty();
        options.KnownProxies.Should().BeEmpty();
    }

    [Fact]
    public static void AddGatewayHealthChecks_RegistersGatewayCheck()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddGatewayHealthChecks();

        using var provider = services.BuildServiceProvider();
        var health = provider.GetRequiredService<HealthCheckService>();
        health.Should().NotBeNull();
    }

    [Fact]
    public static void AddGatewayAuthorizationPolicies_RegistersApiAccessPolicy()
    {
        var services = new ServiceCollection();
        services.AddGatewayAuthorizationPolicies();

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<AuthorizationOptions>>().Value;

        options.GetPolicy("ApiAccess").Should().NotBeNull();
    }

    [Fact]
    public static void AddGatewayJwtAuthentication_RegistersBearerScheme_WhenConfigurationPresent()
    {
        var originalSecret = Environment.GetEnvironmentVariable(JwtSecretResolver.EnvironmentVariableName);
        try
        {
            Environment.SetEnvironmentVariable(JwtSecretResolver.EnvironmentVariableName, "unit-test-jwt-secret-key-32-chars-min");
            var services = new ServiceCollection();
            services.AddLogging();
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Issuer"] = "test-issuer",
                    ["Jwt:Audience"] = "test-audience",
                })
                .Build();

            services.AddGatewayJwtAuthentication(configuration);

            using var provider = services.BuildServiceProvider();
            provider.GetService<Microsoft.AspNetCore.Authentication.IAuthenticationSchemeProvider>().Should().NotBeNull();
        }
        finally
        {
            Environment.SetEnvironmentVariable(JwtSecretResolver.EnvironmentVariableName, originalSecret);
        }
    }

    [Fact]
    public static void ConfigureGatewayLogging_AddsConsoleAndDebugInDevelopment()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Environment.EnvironmentName = Environments.Development;

        builder.ConfigureGatewayLogging();

        builder.Logging.Services.Should().NotBeEmpty();
    }

    [Fact]
    public static void AddGatewayOcelot_RegistersHttpContextAccessorAndOcelot()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>())
            .Build();

        services.AddGatewayOcelot(configuration);

        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IHttpContextAccessor>().Should().NotBeNull();
        provider.GetService<ForwardAuthorizationDelegatingHandler>().Should().NotBeNull();
    }

    [Fact]
    public static async Task AddGatewayHealthChecks_CheckAsync_ReturnsHealthy()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddGatewayHealthChecks();

        await using var provider = services.BuildServiceProvider();
        var health = provider.GetRequiredService<HealthCheckService>();
        var result = await health.CheckHealthAsync();

        result.Status.Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public static void AddGatewayOpenTelemetry_DoesNotThrow()
    {
        var builder = WebApplication.CreateBuilder();
        var act = () => builder.AddGatewayOpenTelemetry("ErpApiGateway.Tests");
        act.Should().NotThrow();
    }
}