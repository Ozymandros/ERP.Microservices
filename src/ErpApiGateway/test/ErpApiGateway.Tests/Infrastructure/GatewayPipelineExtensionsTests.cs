using System.Net;
using ErpApiGateway.Infrastructure;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace ErpApiGateway.Tests.Infrastructure;

public class GatewayPipelineExtensionsTests
{
    [Fact]
    public static async Task UseForwardAuthorizationCapture_StoresAuthorizationHeaderInItems()
    {
        await using var app = await BuildTestApp(app =>
        {
            app.UseForwardAuthorizationCapture();
            app.MapGet("/", (HttpContext context) =>
            {
                var value = context.Items["OcelotForwardAuthorization"] as string ?? string.Empty;
                return Results.Text(value);
            });
        });

        using var client = CreateClient(app);
        var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer pipeline.jwt");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.Should().Be("Bearer pipeline.jwt");
    }

    [Fact]
    public static async Task ConfigureGatewayEnvironmentPipeline_InDevelopment_RegistersScalarEndpoint()
    {
        await using var app = await BuildGatewayApp(Environments.Development, app => app.ConfigureGatewayEnvironmentPipeline());

        using var client = CreateClient(app);
        var response = await client.GetAsync("/scalar");

        response.StatusCode.Should().NotBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public static async Task UseGatewayDocs_WhenSitePathMissing_DoesNotThrow()
    {
        var missingPath = Path.Combine(Path.GetTempPath(), "missing-docs-site", Guid.NewGuid().ToString("N"));

        await using var app = await BuildTestApp(a => a.UseGatewayDocs(missingPath));

        using var client = CreateClient(app);
        var response = await client.GetAsync("/docs");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public static async Task UseGatewayDocs_RedirectsDocsRootToIndexHtml()
    {
        var sitePath = Path.Combine(Path.GetTempPath(), "erp-gateway-docs", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sitePath);
        await File.WriteAllTextAsync(Path.Combine(sitePath, "index.html"), "<html>docs</html>");

        try
        {
            await using var app = await BuildTestApp(app => app.UseGatewayDocs(sitePath));

            using var client = CreateClient(app);
            var response = await client.GetAsync("/docs");

            response.StatusCode.Should().Be(HttpStatusCode.Redirect);
            response.Headers.Location!.OriginalString.Should().Be("/docs/index.html");
        }
        finally
        {
            Directory.Delete(sitePath, recursive: true);
        }
    }

    private static async Task<WebApplication> BuildGatewayApp(string environmentName, Action<WebApplication> configure)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Environment.EnvironmentName = environmentName;
        builder.Configuration.SetBasePath(AppContext.BaseDirectory);
        builder.Configuration.AddGatewayOcelotConfiguration(builder.Environment);
        var app = builder.Build();
        configure(app);
        await app.StartAsync();
        return app;
    }

    private static async Task<WebApplication> BuildTestApp(Action<WebApplication> configure)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var app = builder.Build();
        configure(app);
        await app.StartAsync();
        return app;
    }

    private static HttpClient CreateClient(WebApplication app)
    {
        var server = (TestServer)app.Services.GetRequiredService<IServer>();
        return server.CreateClient();
    }
}