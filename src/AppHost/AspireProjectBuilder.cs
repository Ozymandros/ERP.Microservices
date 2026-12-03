using Aspire.Hosting.Azure;
using Aspire.Hosting.Dotnet;
using CommunityToolkit.Aspire.Hosting.Dapr;

namespace AppHost;

/// <summary>
/// Provides Aspire Project Builder functionality.
/// </summary>
public class AspireProjectBuilder
{
    private int _httpPort = 6000;
    //private int _daprHttpPort = 3500;
    //private int _daprGrpcPort = 45000;
    //private int _metricsPort = 9090;

    private readonly IDistributedApplicationBuilder _builder;
    private readonly IResourceBuilder<SqlServerServerResource>? _sqlServer;
    private readonly IResourceBuilder<AzureSqlServerResource>? _sqlAzureServer;

    private readonly string? _keyVault;
    private readonly IResourceBuilder<ParameterResource>? _jwtSecretKey;

    /// <summary>
    /// Initializes a new instance of the AspireProjectBuilder class.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="sqlServer">The sql Server.</param>
    /// <param name="sqlAzureServer">The sql Azure Server.</param>
    /// <param name="keyVault">The key Vault.</param>
    /// <param name="jwtSecretKey">The jwt Secret Key.</param>
    public AspireProjectBuilder(
        IDistributedApplicationBuilder builder,
        IResourceBuilder<SqlServerServerResource>? sqlServer = null,
        IResourceBuilder<AzureSqlServerResource>? sqlAzureServer = null,
        string? keyVault = null,
        IResourceBuilder<ParameterResource>? jwtSecretKey = null
        )
    {
        _builder = builder;
        _sqlServer = sqlServer;
        _sqlAzureServer = sqlAzureServer;
        _keyVault = keyVault;
        _jwtSecretKey = jwtSecretKey;
    }

    /// <summary>
    /// Add Web Project. Creates a new project with the specified type and adds it to the builder. The project is configured with Dapr, environment variables, and optional Redis and Application Insights resources.
    /// </summary>
    /// <typeparam name="T">The type of the project.</typeparam>
    /// <param name="redis">The redis resource.</param>
    /// <param name="origin">The origins allowed to access the project.</param>
    /// <param name="isDeployment">Whether the execution is in deployment mode (publishing).</param>
    /// <param name="applicationInsights">The application insights resource, for monitoring and logging.</param>
    /// <param name="pubSub">The pub sub resource. Dapr component resource for pub/sub.</param>
    /// <param name="stateStore">The state store resource. Dapr component resource for state store.</param>
    /// <param name="hasDatabase">Whether the project has a database and should be added to the project.</param>
    /// <returns>The project builder.</returns>
    /// <exception cref="ArgumentException">Thrown when the type name does not contain at least one underscore separator.</exception>
    public IResourceBuilder<DotnetProjectResource> AddDotNetApiProject<T>(
        IResourceBuilder<RedisResource>? redis = null,
        string? origin = null,
        bool isDeployment = false,
        IResourceBuilder<AzureApplicationInsightsResource>? applicationInsights = null,
        IResourceBuilder<IDaprComponentResource>? pubSub = null,
        IResourceBuilder<IDaprComponentResource>? stateStore = null,
        bool hasDatabase = true)
        where T : IProjectMetadata, new()
    {
        // Extract service name from type name
        // Example: "MyApp_Billing_API" -> "Billing"
        var typeName = typeof(T).Name;
        var parts = typeName.Split('_');

        if (parts.Length < 2)
        {
            throw new ArgumentException(
                $"Type name '{typeName}' must contain at least one underscore separator. " +
                "Expected format: Prefix_ServiceName_Suffix");
        }

        // Get middle word (index 1)
        var serviceName = parts[1];
        var serviceNameLower = serviceName.ToLower();

        // Create database and service names
        var dbName = $"{serviceName}DB";
        var serviceResourceName = $"{serviceNameLower}-service";
        var daprAppId = $"{serviceNameLower}-service";

        // Get current ports and increment (thread-safe)
        var httpPort = Interlocked.Increment(ref _httpPort);
        // Avoid explicit loopback binding to prevent conflicts with existing localhost bindings.
        // Let Kestrel/ASPNETCORE_URLS use localhost to match launch profiles.
        var aspNetCoreUrls = "http://localhost:" + httpPort;
        //var daprHttpPort = _daprHttpPort++;
        //var daprGrpcPort = _daprGrpcPort++;
        //var metricsPort = _metricsPort++;

        // AppHost owns ports/URLs — do not apply launchSettings applicationUrl (e.g. audit https://7062).
        var project = _builder.AddDotnetProject(serviceResourceName, new T().ProjectPath, options => options.ExcludeLaunchProfile = true);

        var sidecarOptions = new DaprSidecarOptions
        {
            AppId = daprAppId,
            AppPort = httpPort,
            // Note: Placement and Scheduler connection errors are harmless warnings.
            // - Placement (port 6050): Only needed for Dapr Actors (we don't use actors)
            // - Scheduler (port 6060): Only needed for scheduled jobs/workflows (we don't use)
            // PubSub and State Store work perfectly without these services.
        };
        // Configure project
        // Note: Aspire uses its own integrated Dapr runtime version (currently 1.15.x)
        // The Dapr CLI installation in DevContainer does not affect the sidecar version
        // Scheduler and Placement connection errors are harmless warnings (not used)
        if (_jwtSecretKey is null)
        {
            throw new InvalidOperationException(
                "JWT secret parameter is required. Pass jwtSecretKey to CreateProjectBuilder.");
        }

        project = project
            .WithDaprSidecar(CreateSidecarMapping(sidecarOptions, pubSub, stateStore))
            .WithEnvironment("Jwt__SecretKey", _jwtSecretKey)
            .WithEnvironment("Jwt__Issuer", _builder.Configuration["Jwt:Issuer"])
            .WithEnvironment("Jwt__Audience", _builder.Configuration["Jwt:Audience"])
            .WithEnvironment("ASPNETCORE_URLS", aspNetCoreUrls)
            .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
            .WithEnvironment("DOTNET_ENVIRONMENT", "Development")
            .WithEnvironment("ALLOWED_ORIGINS", origin)
            .WithExternalHttpEndpoints()
            // Let Aspire inject OTEL_EXPORTER_OTLP_ENDPOINT to the dashboard OTLP port.
            // Hardcoding localhost:4317 overrides that and leaves Metrics/Logs empty.
            .WithEnvironment("OTEL_SERVICE_NAME", serviceName)
            .PublishAsDockerFile();

        IResourceBuilder<IResourceWithConnectionString>? database = hasDatabase ? isDeployment ? _sqlAzureServer?.AddDatabase(dbName) : _sqlServer?.AddDatabase(dbName) : null;
        if (database is not null)
        {
            project = project.WaitFor(database);
            project = project.WithReference(database);
        }

        //    project = project.WithHttpEndpoint(port: httpPort, name: "http") // use default name
        //.WithHttpHealthCheck(path: "/health", statusCode: 200);

        // Application Insights
        if (applicationInsights is not null)
        {
            project = project
                .WaitFor(applicationInsights)
                .WithReference(applicationInsights);
        }

        // Redis Cache
        if (redis is not null)
            project
                //.WaitFor(store)
                //.WithReference(store)
                .WaitFor(redis)
                .WithReference(redis);

        return project;

        static Action<IResourceBuilder<IDaprSidecarResource>> CreateSidecarMapping(
            DaprSidecarOptions sidecarOptions,
            IResourceBuilder<IDaprComponentResource>? pubSub,
            IResourceBuilder<IDaprComponentResource>? stateStore)
        {
            if (pubSub is not null)
                if (stateStore is not null)
                    return sidecar => sidecar.WithOptions(sidecarOptions).WithReference(stateStore).WithReference(pubSub);
                else
                    return sidecar => sidecar.WithOptions(sidecarOptions).WithReference(pubSub);

            return sidecar => sidecar.WithOptions(sidecarOptions);
        }
    }

    // Optionally reset counters
    /// <summary>Resets the port counters to the specified values.</summary>
    /// Reset counters.
    /// <param name="httpPort">The http Port.</param>
    /// <param name="daprHttpPort">The dapr Http Port.</param>
    /// <param name="daprGrpcPort">The dapr Grpc Port.</param>
    /// <param name="metricsPort">The metrics Port.</param>
    public void ResetCounters(
        int httpPort = 6001,
        int daprHttpPort = 3501,
        int daprGrpcPort = 46001,
        int metricsPort = 9091)
    {
        _httpPort = httpPort;
        //_daprHttpPort = daprHttpPort;
        //_daprGrpcPort = daprGrpcPort;
        //_metricsPort = metricsPort;
    }
}

// Extension method for cleaner usage

/// <summary>
/// Provides Aspire Project Builder Extensions functionality. Provides a static method for creating an AspireProjectBuilder instance.
/// </summary>
public static class AspireProjectBuilderExtensions
{
    /// <summary>
    /// Creates a project builder.
    /// </summary>
    /// <param name="builder">The aspire app builder.</param>
    /// <param name="sqlServer">The SQL Server resource.</param>
    /// <param name="sqlAzure">The SQL Azure resource.</param>
    /// <param name="keyVault">The Key Vault name.</param>
    /// <param name="jwtSecretKey">The JWT Secret Key resource.</param>
    /// <returns>The project builder.</returns>
    public static AspireProjectBuilder CreateProjectBuilder(
        this IDistributedApplicationBuilder builder,
        IResourceBuilder<SqlServerServerResource>? sqlServer = null,
        IResourceBuilder<AzureSqlServerResource>? sqlAzure = null,
        string? keyVault = null,
        IResourceBuilder<ParameterResource>? jwtSecretKey = null)
    {
        return new AspireProjectBuilder(builder, sqlServer, sqlAzure, keyVault, jwtSecretKey);
    }
}