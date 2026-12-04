using Microsoft.Extensions.FileProviders;
using Scalar.AspNetCore;

namespace ErpApiGateway.Infrastructure;

/// <summary>HTTP pipeline configuration for the API gateway.</summary>
public static class GatewayPipelineExtensions
{
    private const string DocsCategory = "ErpApiGateway.Docs";

    /// <summary>Maps Scalar in non-production; otherwise enables HTTPS redirection.</summary>
    public static WebApplication ConfigureGatewayEnvironmentPipeline(this WebApplication app)
    {
        if (!app.Environment.IsProduction())
        {
            app.MapGatewayScalarApiReference();
        }
        else
        {
            app.UseHttpsRedirection();
        }

        return app;
    }

    /// <summary>Serves DocFX static content under <c>/docs</c> when the site folder exists.</summary>
    public static WebApplication UseGatewayDocs(this WebApplication app, string sitePath)
    {
        if (!Directory.Exists(sitePath))
        {
            app.Services.GetRequiredService<ILoggerFactory>()
                .CreateLogger(DocsCategory)
                .LogWarning("DocFX _site directory not found.");
            return app;
        }

        app.Use(async (context, next) =>
        {
            var path = context.Request.Path.Value;
            if (path == "/docs" || path == "/docs/")
            {
                context.Response.Redirect("/docs/index.html", permanent: false);
                return;
            }

            await next();
        });

        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(sitePath),
            RequestPath = "/docs"
        });

        return app;
    }

    /// <summary>Copies the Authorization header for Ocelot downstream forwarding.</summary>
    public static WebApplication UseForwardAuthorizationCapture(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            if (context.Request.Headers.TryGetValue("Authorization", out var authorization))
            {
                context.Items["OcelotForwardAuthorization"] = authorization.ToString();
            }

            await next();
        });

        return app;
    }

    /// <summary>Registers Scalar API reference for OpenAPI routes discovered from Ocelot configuration.</summary>
    public static void MapGatewayScalarApiReference(this WebApplication app)
    {
        var configuration = app.Services.GetRequiredService<IConfiguration>();
        var endpoints = GatewayScalarEndpointDiscovery.DiscoverOpenApiRoutes(configuration);
        if (endpoints.Count == 0)
        {
            return;
        }

        app.MapScalarApiReference("/scalar", (options, httpContext) =>
        {
            options.WithTitle("ERP Centralized Gateway API")
                   .WithTheme(ScalarTheme.Moon)
                   .WithDefaultHttpClient(ScalarTarget.CSharp, ScalarClient.HttpClient);

            var publicBaseUrl = GatewayUrlResolver.GetPublicBaseUrl(httpContext, configuration);

            var servers = new List<ScalarServer>();
            for (var i = 0; i < endpoints.Count; i++)
            {
                var (serviceDisplayName, upstreamPath) = endpoints[i];
                var servicePrefix = upstreamPath.Split('/', StringSplitOptions.RemoveEmptyEntries)[0];
                var serverUrl = $"{publicBaseUrl}/{servicePrefix}";
                servers.Add(new(serverUrl, serviceDisplayName));
                options.AddDocument(servicePrefix, serviceDisplayName, upstreamPath, isDefault: i == 0);
            }

            options.Servers = servers;
        }).ShortCircuit();
    }
}

/// <summary>Discovers downstream OpenAPI document routes from Ocelot configuration.</summary>
internal static class GatewayScalarEndpointDiscovery
{
    internal static List<(string ServiceDisplayName, string UpstreamPath)> DiscoverOpenApiRoutes(IConfiguration configuration)
    {
        var routesConfig = configuration.GetSection("Routes").GetChildren();
        var endpoints = new List<(string ServiceDisplayName, string UpstreamPath)>();

        foreach (var route in routesConfig)
        {
            var upstreamPath = route.GetValue<string>("UpstreamPathTemplate");
            if (string.IsNullOrEmpty(upstreamPath) || !upstreamPath.EndsWith("openapi/v1.json"))
            {
                continue;
            }

            var parts = upstreamPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                continue;
            }

            var servicePrefix = parts[0];
            var serviceDisplayName = $"{char.ToUpperInvariant(servicePrefix[0])}{servicePrefix.Substring(1)} Service";
            endpoints.Add((serviceDisplayName, upstreamPath));
        }

        return endpoints;
    }
}