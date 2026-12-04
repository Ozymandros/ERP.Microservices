using ErpApiGateway.Infrastructure;
using MyApp.Shared.Infrastructure.Extensions;
using Microsoft.AspNetCore.HttpOverrides;
using Ocelot.Middleware;

var builder = WebApplication.CreateBuilder(args);

var serviceName = builder.Environment.ApplicationName
    ?? typeof(Program).Assembly.GetName().Name
    ?? "ErpApiGateway";

builder.AddGatewayOpenTelemetry(serviceName);
builder.Configuration.AddGatewayOcelotConfiguration(builder.Environment);

builder.Services
    .AddGatewayForwardedHeaders()
    .AddGatewayOcelot(builder.Configuration)
    .AddGatewayJwtAuthentication(builder.Configuration)
    .AddGatewayAuthorizationPolicies();

builder.Services.AddAllowFrontendCors(builder.Configuration, builder.Environment);
builder.Services.AddGatewayHealthChecks();
builder.ConfigureGatewayLogging();

var app = builder.Build();

app.UseForwardedHeaders();

app.UseHealthChecks("/health");
app.UseHealthChecks("/health/live");
app.UseHealthChecks("/health/ready");

app.UseRouting();

var sitePath = DocsSitePathResolver.Resolve(app.Environment);
app.UseGatewayDocs(sitePath);
app.ConfigureGatewayEnvironmentPipeline();

app.UseCors("AllowFrontend");
app.UseAuthentication();
app.UseAuthorization();
app.UseForwardAuthorizationCapture();

await app.UseOcelot();
await app.RunAsync();