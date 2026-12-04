using System.Net;
using System.Net.Http.Headers;
using ErpApiGateway.Infrastructure;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Moq;

namespace ErpApiGateway.Tests.Infrastructure;

public class ForwardAuthorizationDelegatingHandlerTests
{
    [Fact]
    public static async Task SendAsync_ForwardsAuthorizationFromHttpContextItems()
    {
        const string bearer = "Bearer upstream.jwt";
        var context = new DefaultHttpContext();
        context.Items["OcelotForwardAuthorization"] = bearer;

        var accessor = new Mock<IHttpContextAccessor>();
        accessor.Setup(a => a.HttpContext).Returns(context);

        var capturing = new CapturingHandler();
        var sut = new ForwardAuthorizationDelegatingHandler(accessor.Object) { InnerHandler = capturing };

        using var client = CreateClient(sut);
        await client.GetAsync("https://downstream/api");

        capturing.LastRequest!.Headers.Authorization.Should().Be(AuthenticationHeaderValue.Parse(bearer));
    }

    [Fact]
    public static async Task SendAsync_ForwardsAuthorizationFromRequestHeader_WhenItemMissing()
    {
        const string bearer = "Bearer header.jwt";
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = bearer;

        var accessor = new Mock<IHttpContextAccessor>();
        accessor.Setup(a => a.HttpContext).Returns(context);

        var capturing = new CapturingHandler();
        var sut = new ForwardAuthorizationDelegatingHandler(accessor.Object) { InnerHandler = capturing };

        using var client = CreateClient(sut);
        await client.GetAsync("https://downstream/api");

        capturing.LastRequest!.Headers.Authorization!.Scheme.Should().Be("Bearer");
        capturing.LastRequest.Headers.Authorization.Parameter.Should().Be("header.jwt");
    }

    [Fact]
    public static async Task SendAsync_ReplacesOcelotPlaceholderAuthorization()
    {
        const string bearer = "Bearer real.jwt";
        var context = new DefaultHttpContext();
        context.Items["OcelotForwardAuthorization"] = bearer;

        var accessor = new Mock<IHttpContextAccessor>();
        accessor.Setup(a => a.HttpContext).Returns(context);

        var capturing = new CapturingHandler();
        var sut = new ForwardAuthorizationDelegatingHandler(accessor.Object) { InnerHandler = capturing };

        using var client = CreateClient(sut);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "Header:Authorization");
        await client.GetAsync("https://downstream/api");

        capturing.LastRequest!.Headers.Authorization.Should().Be(AuthenticationHeaderValue.Parse(bearer));
    }

    [Fact]
    public static async Task SendAsync_DoesNotReplaceValidBearerOnDownstreamRequest()
    {
        var context = new DefaultHttpContext();
        context.Items["OcelotForwardAuthorization"] = "Bearer other.jwt";

        var accessor = new Mock<IHttpContextAccessor>();
        accessor.Setup(a => a.HttpContext).Returns(context);

        var capturing = new CapturingHandler();
        var sut = new ForwardAuthorizationDelegatingHandler(accessor.Object) { InnerHandler = capturing };

        using var client = CreateClient(sut);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "already-set");
        await client.GetAsync("https://downstream/api");

        capturing.LastRequest!.Headers.Authorization!.Parameter.Should().Be("already-set");
    }

    private static HttpClient CreateClient(ForwardAuthorizationDelegatingHandler handler) =>
        new(handler, disposeHandler: true);

    private sealed class CapturingHandler : DelegatingHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}