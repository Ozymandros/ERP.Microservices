using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using MyApp.Shared.Domain.Security;
using MyApp.Shared.Infrastructure.Extensions;
using Ocelot.DependencyInjection;
using Ocelot.QualityOfService.Polly;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using System.Security.Claims;
using System.Text;

namespace ErpApiGateway.Infrastructure;

/// <summary>DI registration helpers for the API gateway.</summary>
public static class GatewayServiceCollectionExtensions
{
    private const string AuthenticationCategory = "ErpApiGateway.Authentication";

    /// <summary>Adds OpenTelemetry logging, tracing, and metrics for the gateway.</summary>
    public static WebApplicationBuilder AddGatewayOpenTelemetry(this WebApplicationBuilder builder, string serviceName)
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddOtlpExporter())
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddRuntimeInstrumentation()
                .AddOtlpExporter())
            .WithLogging(logging => logging
                .AddOtlpExporter());

        return builder;
    }

    /// <summary>Configures forwarded headers for reverse-proxy deployments.</summary>
    public static IServiceCollection AddGatewayForwardedHeaders(this IServiceCollection services)
    {
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
                | ForwardedHeaders.XForwardedHost
                | ForwardedHeaders.XForwardedProto
                | ForwardedHeaders.XForwardedPrefix;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        });

        return services;
    }

    /// <summary>Registers Ocelot with Polly QoS and authorization forwarding handler.</summary>
    public static IServiceCollection AddGatewayOcelot(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddTransient<ForwardAuthorizationDelegatingHandler>();
        services.AddOcelot(configuration)
            .AddPolly()
            .AddDelegatingHandler<ForwardAuthorizationDelegatingHandler>(true);
        services.AddMvcCore().AddApiExplorer();

        return services;
    }

    /// <summary>Registers JWT bearer authentication aligned with microservice token validation.</summary>
    public static IServiceCollection AddGatewayJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var jwtSecretKey = JwtSecretResolver.GetRequiredSecretKey();
        var jwtIssuer = configuration["Jwt:Issuer"]
            ?? throw new InvalidOperationException("Jwt:Issuer configuration is required");
        var jwtAudience = configuration["Jwt:Audience"]
            ?? throw new InvalidOperationException("Jwt:Audience configuration is required");
        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecretKey));

        services
            .AddAuthentication("Bearer")
            .AddJwtBearer("Bearer", options =>
            {
                options.MapInboundClaims = false;

                // Symmetric JWT: do not set Authority/Audience (OIDC metadata); match microservice validation.
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = signingKey,
                    ValidateIssuer = true,
                    ValidIssuer = jwtIssuer,
                    ValidateAudience = true,
                    ValidAudience = jwtAudience,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = ClaimTypes.Name,
                    RoleClaimType = ClaimTypes.Role,
                };
                options.RequireHttpsMetadata = configuration.GetValue<bool>("Jwt:RequireHttpsMetadata");
                options.Events = new JwtBearerEvents
                {
                    OnAuthenticationFailed = context =>
                    {
                        var logger = context.HttpContext.RequestServices
                            .GetRequiredService<ILoggerFactory>()
                            .CreateLogger(AuthenticationCategory);
                        var sanitizer = new LogSanitizer();
                        logger.LogWarning(
                            context.Exception,
                            "JWT bearer authentication failed for {Method} {Path}",
                            sanitizer.Sanitize(context.Request.Method),
                            sanitizer.Sanitize(context.Request.Path.Value));
                        return Task.CompletedTask;
                    },
                };
            });

        return services;
    }

    /// <summary>Adds the default API access authorization policy.</summary>
    public static IServiceCollection AddGatewayAuthorizationPolicies(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            options.AddPolicy("ApiAccess", policy => policy.RequireAuthenticatedUser());
        });

        return services;
    }

    /// <summary>Registers gateway health checks.</summary>
    public static IServiceCollection AddGatewayHealthChecks(this IServiceCollection services)
    {
        services.AddHealthChecks()
            .AddCheck("Gateway", () => new HealthCheckResult(HealthStatus.Healthy, "Gateway is operational"));

        return services;
    }

    /// <summary>Configures console and optional debug logging.</summary>
    public static WebApplicationBuilder ConfigureGatewayLogging(this WebApplicationBuilder builder)
    {
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole();
        if (builder.Environment.IsDevelopment())
        {
            builder.Logging.AddDebug();
        }

        return builder;
    }
}