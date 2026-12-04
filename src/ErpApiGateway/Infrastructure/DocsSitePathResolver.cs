namespace ErpApiGateway.Infrastructure;

/// <summary>Resolves the DocFX publish output directory for gateway static docs.</summary>
public static class DocsSitePathResolver
{
    /// <summary>
    /// Returns the path to the <c>_site</c> folder, validating it stays within the expected content layout.
    /// </summary>
    public static string Resolve(IWebHostEnvironment environment)
    {
        if (Directory.Exists("/_site"))
        {
            return "/_site";
        }

        var baseDirectorySite = Path.Combine(AppContext.BaseDirectory, "_site");
        if (Directory.Exists(baseDirectorySite))
        {
            return baseDirectorySite;
        }

        var relativePath = Path.Combine(environment.ContentRootPath, "..", "_site");
        var sitePath = Path.GetFullPath(relativePath);

        var contentRootFullPath = Path.GetFullPath(environment.ContentRootPath);
        if (!sitePath.StartsWith(contentRootFullPath, StringComparison.OrdinalIgnoreCase) &&
            !sitePath.StartsWith(Path.GetDirectoryName(contentRootFullPath) ?? "", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Resolved site path '{sitePath}' is outside expected directory structure.");
        }

        return sitePath;
    }
}