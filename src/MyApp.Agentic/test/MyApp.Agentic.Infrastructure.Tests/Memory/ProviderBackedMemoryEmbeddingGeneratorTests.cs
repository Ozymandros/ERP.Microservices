using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using MyApp.Agentic.Infrastructure.Memory;
using Xunit;

namespace MyApp.Agentic.Infrastructure.Tests.Memory;

public class ProviderBackedMemoryEmbeddingGeneratorTests
{
    private readonly DeterministicTextEmbeddingGenerator _fallback = new();

    private ProviderBackedMemoryEmbeddingGenerator CreateSut(HttpMessageHandler handler) =>
        new(new StubHttpClientFactory(handler), _fallback, NullLogger<ProviderBackedMemoryEmbeddingGenerator>.Instance);

    [Fact]
    public async Task GenerateEmbeddingAsync_BlankApiKey_UsesFallback()
    {
        var handler = new StubHandler(_ => throw new InvalidOperationException("should not call provider"));
        var sut = CreateSut(handler);
        var provider = new MemoryEmbeddingProviderContext("", "https://api.openai.com/v1", "text-embedding-3-small");

        var result = await sut.GenerateEmbeddingAsync("hello", provider);

        result.Should().HaveCount(sut.VectorSize);
        handler.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task GenerateEmbeddingAsync_ProviderSuccess_ReturnsNormalizedVector()
    {
        var json = """{"data":[{"embedding":[0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5]}]}""";
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });
        var sut = CreateSut(handler);
        var provider = new MemoryEmbeddingProviderContext("sk-test", "https://api.openai.com/v1", "text-embedding-3-small");

        var result = await sut.GenerateEmbeddingAsync("hello", provider);

        result.Should().HaveCount(sut.VectorSize);
        result.Take(8).Should().OnlyContain(v => Math.Abs(v) > 0);
        handler.CallCount.Should().Be(1);
        handler.LastRequest!.Headers.Authorization!.Parameter.Should().Be("sk-test");
        handler.LastRequest.RequestUri!.AbsolutePath.Should().EndWith("/embeddings");
    }

    [Fact]
    public async Task GenerateEmbeddingAsync_BaseUrlAlreadyEndsWithEmbeddings_DoesNotDuplicate()
    {
        var json = """{"data":[{"embedding":[1,0,0]}]}""";
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });
        var sut = CreateSut(handler);
        var provider = new MemoryEmbeddingProviderContext("key", "https://example.com/v1/embeddings", "custom-model");

        await sut.GenerateEmbeddingAsync("x", provider);

        handler.LastRequest!.RequestUri!.ToString().Should().Be("https://example.com/v1/embeddings");
    }

    [Fact]
    public async Task GenerateEmbeddingAsync_EmptyBaseUrl_DefaultsToOpenAi()
    {
        var json = """{"data":[{"embedding":[1,0]}]}""";
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });
        var sut = CreateSut(handler);
        var provider = new MemoryEmbeddingProviderContext("key", "  ", "");

        await sut.GenerateEmbeddingAsync("x", provider);

        handler.LastRequest!.RequestUri!.ToString().Should().Be("https://api.openai.com/v1/embeddings");
    }

    [Fact]
    public async Task GenerateEmbeddingAsync_InvalidPayload_FallsBack()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"data":[]}""", Encoding.UTF8, "application/json")
        });
        var sut = CreateSut(handler);
        var provider = new MemoryEmbeddingProviderContext("key", "https://api.openai.com/v1", "m");

        var result = await sut.GenerateEmbeddingAsync("hello", provider);
        var fallback = await _fallback.GenerateEmbeddingAsync("hello", provider);

        result.Should().Equal(fallback);
    }

    [Fact]
    public async Task GenerateEmbeddingAsync_HttpFailure_FallsBack()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.BadGateway));
        var sut = CreateSut(handler);
        var provider = new MemoryEmbeddingProviderContext("key", "https://api.openai.com/v1", "m");

        var result = await sut.GenerateEmbeddingAsync("hello", provider);
        var fallback = await _fallback.GenerateEmbeddingAsync("hello", provider);

        result.Should().Equal(fallback);
    }

    [Fact]
    public async Task GenerateEmbeddingAsync_NullText_UsesEmptyString()
    {
        var handler = new StubHandler(_ => throw new InvalidOperationException("no http"));
        var sut = CreateSut(handler);
        var provider = new MemoryEmbeddingProviderContext(string.Empty, "https://api.openai.com/v1", "m");

        var result = await sut.GenerateEmbeddingAsync(null!, provider);
        var fallback = await _fallback.GenerateEmbeddingAsync(string.Empty, provider);

        result.Should().Equal(fallback);
    }

    [Fact]
    public async Task GenerateEmbeddingAsync_DoubleValues_ParsedSuccessfully()
    {
        var json = """{"data":[{"embedding":[0.25,0.75,1.5]}]}""";
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });
        var sut = CreateSut(handler);
        var provider = new MemoryEmbeddingProviderContext("key", "https://api.openai.com/v1", "m");

        var result = await sut.GenerateEmbeddingAsync("hi", provider);

        result.Should().HaveCount(sut.VectorSize);
        Math.Abs(result[0]).Should().BeGreaterThan(0);
    }

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public int CallCount { get; private set; }
        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            LastRequest = request;
            return Task.FromResult(responder(request));
        }
    }
}
