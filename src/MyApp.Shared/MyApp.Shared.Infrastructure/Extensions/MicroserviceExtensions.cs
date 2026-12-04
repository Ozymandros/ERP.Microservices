using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyApp.Shared.Domain.Caching;
using MyApp.Shared.Domain.Permissions;
using MyApp.Shared.Domain.Repositories;
using MyApp.Shared.Infrastructure.Caching;
using MyApp.Shared.Infrastructure.OpenApi;
using MyApp.Shared.Infrastructure.Repositories;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;

namespace MyApp.Shared.Infrastructure.Extensions;

/// <summary>
/// Extension methods for common microservice configuration
/// </summary>
public static class MicroserviceExtensions
{
    /// <summary>
    /// Adds a service defaults.
    /// Configures: Dapr, OpenTelemetry, Controllers, OpenAPI, Authentication, Database, Health Checks, CORS, AutoMapper.
    /// 
    /// Note: Redis cache must be configured separately before calling this method:
    ///   builder.AddRedisDistributedCache("cache");  // Aspire extension - must be called first
    ///   builder.AddServiceDefaults(...);
    /// This is because AddRedisDistributedCache requires the Aspire Redis resource reference,
    /// which is only available in the AppHost project context.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="options">The options.</param>
    public static WebApplicationBuilder AddServiceDefaults(
        this WebApplicationBuilder builder,
        MicroserviceConfigurationOptions? options = null)
    {
        options ??= new MicroserviceConfigurationOptions();
        options.ServiceName = builder.ResolveServiceName(options);

        if (options.EnableDapr)
            builder.Services.AddMicroserviceMessaging();

        if (options.EnableOpenTelemetry)
            builder.AddOpenTelemetryDefaults(options.ServiceName);

        builder.AddControllersAndOpenApi();

        if (options.EnableAuthentication)
            builder.Services.AddJwtAuthentication(builder.Configuration);

        builder.AddDatabaseAndHealthChecks(options);

        builder.Services.AddHttpContextAccessor();

        if (options.EnableDapr)
            builder.Services.AddScoped<IPermissionChecker, PermissionChecker>();

        // AddRedisDistributedCache("cache") must run in the API project before AddServiceDefaults (Aspire Redis reference).
        if (options.EnableRedisCache)
            builder.Services.AddScoped<ICacheService, DistributedCacheWrapper>();

        if (options.EnableAutoMapper && options.AutoMapperAssembly != null)
            builder.Services.AddAutoMapper(cfg => { }, options.AutoMapperAssembly);

        builder.Services.AddAllowFrontendCors(builder.Configuration, builder.Environment);

        if (options.DbContextType != null)
            builder.RegisterUnitOfWork(options);

        options.ConfigureServiceDependencies?.Invoke(builder.Services);
        builder.RegisterMicroserviceOptionsSnapshot(options);

        return builder;
    }

    /// <summary>
    /// Use service defaults.
    /// Configures: Database migrations, OpenAPI, Scalar docs (dev), HTTPS redirect, Routing, CORS,
    /// Authentication, Authorization, Controllers, Health checks, Dapr pub/sub subscriptions.
    /// 
    /// If options are not provided, automatically reuses options from AddServiceDefaults via DI.
    /// This means you can call: app.UseServiceDefaults(); without passing options again.
    /// </summary>
    /// <param name="app">The app.</param>
    /// <param name="options">The options.</param>
    public static WebApplication UseServiceDefaults(
        this WebApplication app,
        MicroserviceConfigurationOptions? options = null)
    {
        // Try to reuse options from AddServiceDefaults via DI if not provided
        // NOTE: Use IOptionsMonitor<T> instead of IOptionsSnapshot<T> because IOptionsSnapshot is scoped
        // and cannot be resolved from the root provider (app.Services) during startup
        if (options == null)
        {
            try
            {
                var configMonitor = app.Services.GetService<IOptionsMonitor<MicroserviceConfigurationOptions>>();
                options = configMonitor?.CurrentValue ?? new MicroserviceConfigurationOptions();
            }
            catch (InvalidOperationException)
            {
                // Options not registered in DI, use defaults
                options = new MicroserviceConfigurationOptions();
            }
        }

        // Apply database migrations if DbContext is configured
        if (options.DbContextType != null)
        {
            using (var scope = app.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetService(options.DbContextType) as DbContext;
                if (dbContext != null)
                {
                    dbContext.Database.Migrate();
                }
            }
        }

        // Map OpenAPI endpoint
        app.MapOpenApi();

        // Scalar API documentation (development only)
        if (app.Environment.IsDevelopment())
        {
            app.MapScalarApiReference();
        }

        // Dapr invokes over HTTP; HTTPS redirection breaks sidecar calls in local dev.
        if (!app.Environment.IsDevelopment())
            app.UseHttpsRedirection();

        // Routing
        app.UseRouting();

        // Dapr pub/sub delivers CloudEvents; unwrap before model binding on [Topic] handlers.
        if (options.EnableDapr)
            app.UseCloudEvents();

        // CORS
        app.UseCors("AllowFrontend");

        // Authentication & Authorization
        if (options.EnableAuthentication)
        {
            app.UseAuthentication();
            app.UseAuthorization();
        }

        // Controllers
        app.MapControllers();

        // Registers /dapr/subscribe and wires [Topic] endpoints to the Dapr sidecar
        if (options.EnableDapr)
            app.MapSubscribeHandler();

        // Health checks
        if (options.EnableHealthChecks)
            app.UseCustomHealthChecks();

        return app;
    }

    public static string ResolveServiceName(
        this WebApplicationBuilder builder,
        MicroserviceConfigurationOptions options) =>
        options.ServiceName
        ?? builder.Environment.ApplicationName
        ?? System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name
        ?? "UnknownService";

    public static WebApplicationBuilder AddControllersAndOpenApi(this WebApplicationBuilder builder)
    {
        builder.Services.AddControllers();
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddOpenApi(apiOptions =>
        {
            apiOptions.AddDocumentTransformer<JwtSecuritySchemeDocumentTransformer>();
            apiOptions.AddDocumentTransformer<DateTimeSchemaDocumentTransformer>();
            apiOptions.AddSchemaTransformer(ApplyDateTimeStringSchema);
            apiOptions.AddSchemaTransformer<DateTimeSchemaTransformer>();
        });

        return builder;
    }

    public static Task ApplyDateTimeStringSchema(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        if (context.JsonTypeInfo.Type == typeof(DateTime) || context.JsonTypeInfo.Type == typeof(DateTime?))
        {
            schema.Type = JsonSchemaType.String;
            schema.Format = "date-time";
            schema.Default = null;
            schema.Examples = null;
        }

        return Task.CompletedTask;
    }

    public static WebApplicationBuilder AddDatabaseAndHealthChecks(
        this WebApplicationBuilder builder,
        MicroserviceConfigurationOptions options)
    {
        if (options.DbContextType != null && !string.IsNullOrEmpty(options.ConnectionStringKey))
        {
            builder.RegisterDbContext(options);
            if (options.EnableHealthChecks)
                builder.Services.AddCustomHealthChecks(builder.GetRequiredConnectionString(options));

            return builder;
        }

        if (options.EnableHealthChecks)
        {
            builder.Services.AddHealthChecks()
                .AddCheck(
                    "self",
                    () => Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy(),
                    tags: new[] { "api" });
        }

        return builder;
    }

    public static string GetRequiredConnectionString(
        this WebApplicationBuilder builder,
        MicroserviceConfigurationOptions options) =>
        builder.Configuration.GetConnectionString(options.ConnectionStringKey!)
        ?? throw new InvalidOperationException($"Connection string '{options.ConnectionStringKey}' not found.");

    public static WebApplicationBuilder RegisterDbContext(
        this WebApplicationBuilder builder,
        MicroserviceConfigurationOptions options)
    {
        var connectionString = builder.GetRequiredConnectionString(options);
        var addDbContextMethod = typeof(EntityFrameworkServiceCollectionExtensions)
            .GetMethods()
            .First(m => m.Name == nameof(EntityFrameworkServiceCollectionExtensions.AddDbContext)
                        && m.IsGenericMethodDefinition
                        && m.GetGenericArguments().Length == 1
                        && m.GetParameters().Length == 4);

        var genericMethod = addDbContextMethod.MakeGenericMethod(options.DbContextType!);
        genericMethod.Invoke(null,
        [
            builder.Services,
            (Action<DbContextOptionsBuilder>)(opts =>
                opts.UseSqlServer(connectionString, sqlOptions => sqlOptions.EnableRetryOnFailure())),
            ServiceLifetime.Scoped,
            ServiceLifetime.Scoped
        ]);

        return builder;
    }

    public static WebApplicationBuilder RegisterUnitOfWork(
        this WebApplicationBuilder builder,
        MicroserviceConfigurationOptions options)
    {
        builder.Services.AddScoped<IUnitOfWork>(sp =>
        {
            var dbContext = (DbContext)sp.GetRequiredService(options.DbContextType!);
            return new EfUnitOfWork(dbContext);
        });

        return builder;
    }

    public static WebApplicationBuilder RegisterMicroserviceOptionsSnapshot(
        this WebApplicationBuilder builder,
        MicroserviceConfigurationOptions options)
    {
        builder.Services.Configure<MicroserviceConfigurationOptions>(opt =>
        {
            opt.ServiceName = options.ServiceName;
            opt.ConnectionStringKey = options.ConnectionStringKey;
            opt.DbContextType = options.DbContextType;
            opt.EnableAuthentication = options.EnableAuthentication;
            opt.EnableHealthChecks = options.EnableHealthChecks;
            opt.EnableOpenTelemetry = options.EnableOpenTelemetry;
            opt.EnableDapr = options.EnableDapr;
            opt.EnableRedisCache = options.EnableRedisCache;
            opt.EnableAutoMapper = options.EnableAutoMapper;
            opt.AutoMapperAssembly = options.AutoMapperAssembly;
            opt.RedisConnectionName = options.RedisConnectionName;
            opt.ConfigureServiceDependencies = options.ConfigureServiceDependencies;
        });

        return builder;
    }

    public static WebApplicationBuilder AddOpenTelemetryDefaults(
        this WebApplicationBuilder builder,
        string serviceName)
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
}
