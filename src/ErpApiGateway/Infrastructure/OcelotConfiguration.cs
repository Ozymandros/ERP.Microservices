namespace ErpApiGateway.Infrastructure;

/// <summary>Loads Ocelot JSON configuration and applies environment overrides.</summary>
public static class OcelotConfiguration
{
    /// <summary>
    /// Registers Ocelot JSON sources and applies base URL from environment when present.
    /// </summary>
    public static void AddGatewayOcelotConfiguration(this ConfigurationManager configuration, IHostEnvironment environment)
    {
        configuration.AddJsonFile("ocelot.json", optional: false, reloadOnChange: true);

        // Local Aspire uses localhost ports in ocelot.Development.json. Other environments use ocelot.json
        // only (K8s service DNS). Loading ocelot.Production.json on top of ocelot.json merges Routes arrays
        // and leaves duplicate upstream templates.
        if (environment.IsDevelopment())
        {
            configuration.AddJsonFile("ocelot.Development.json", optional: true, reloadOnChange: true);
        }

        ApplyOcelotBaseUrlFromEnvironment(configuration);
    }

    /// <summary>
    /// Copies Ocelot global base URL from environment or nested config into flattened keys used by Ocelot and Scalar.
    /// </summary>
    public static void ApplyOcelotBaseUrlFromEnvironment(ConfigurationManager configuration)
    {
        // Env Ocelot__GlobalConfiguration__BaseUrl -> Ocelot:GlobalConfiguration:BaseUrl in IConfiguration
        var ocelotBaseUrl = Environment.GetEnvironmentVariable("Ocelot__GlobalConfiguration__BaseUrl")
            ?? configuration["Ocelot:GlobalConfiguration:BaseUrl"];
        if (string.IsNullOrWhiteSpace(ocelotBaseUrl))
        {
            return;
        }

        ocelotBaseUrl = ocelotBaseUrl.TrimEnd('/');
        configuration["GlobalConfiguration:BaseUrl"] = ocelotBaseUrl;

        // Scalar: reuse the same public URL unless Gateway:PublicBaseUrl is explicitly set
        if (string.IsNullOrWhiteSpace(configuration["Gateway:PublicBaseUrl"]))
        {
            configuration["Gateway:PublicBaseUrl"] = ocelotBaseUrl;
        }
    }
}