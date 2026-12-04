using ErpApiGateway.Infrastructure;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace ErpApiGateway.Tests.Infrastructure;

public class DocsSitePathResolverTests
{
    [Fact]
    public static void Resolve_WhenSiblingSiteDirectoryExists_ReturnsFullPath()
    {
        var contentRoot = Path.Combine(Path.GetTempPath(), "erp-gateway-tests", Guid.NewGuid().ToString("N"));
        var parent = Directory.GetParent(contentRoot)!.FullName;
        var siteDir = Path.Combine(parent, "_site");
        Directory.CreateDirectory(siteDir);

        try
        {
            Directory.CreateDirectory(contentRoot);
            var environment = new TestWebHostEnvironment { ContentRootPath = contentRoot };

            var result = DocsSitePathResolver.Resolve(environment);

            result.Should().Be(Path.GetFullPath(siteDir));
        }
        finally
        {
            Directory.Delete(contentRoot, recursive: true);
            if (Directory.Exists(siteDir))
                Directory.Delete(siteDir, recursive: true);
        }
    }

    [Fact]
    public static void Resolve_WhenBaseDirectorySiteExists_ReturnsBaseDirectoryPath()
    {
        var siteDir = Path.Combine(AppContext.BaseDirectory, "_site");
        var created = false;
        if (!Directory.Exists(siteDir))
        {
            Directory.CreateDirectory(siteDir);
            created = true;
        }

        try
        {
            var environment = new TestWebHostEnvironment { ContentRootPath = AppContext.BaseDirectory };
            var result = DocsSitePathResolver.Resolve(environment);
            result.Should().Be(siteDir);
        }
        finally
        {
            if (created && Directory.Exists(siteDir))
                Directory.Delete(siteDir, recursive: true);
        }
    }
}

internal sealed class TestWebHostEnvironment : IWebHostEnvironment
{
    public string ApplicationName { get; set; } = "ErpApiGateway.Tests";
    public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    public string WebRootPath { get; set; } = string.Empty;
    public string EnvironmentName { get; set; } = Environments.Development;
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}