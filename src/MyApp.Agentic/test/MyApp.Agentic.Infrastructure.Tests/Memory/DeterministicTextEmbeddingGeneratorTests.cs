using FluentAssertions;
using MyApp.Agentic.Infrastructure.Memory;
using Xunit;

namespace MyApp.Agentic.Infrastructure.Tests.Memory;

public class DeterministicTextEmbeddingGeneratorTests
{
    private readonly DeterministicTextEmbeddingGenerator _sut = new();
    private static MemoryEmbeddingProviderContext Provider() =>
        new("key", "https://api.openai.com", "model");

    [Fact]
    public async Task GenerateEmbeddingAsync_SameInput_IsDeterministic()
    {
        var a = await _sut.GenerateEmbeddingAsync("hello world", Provider());
        var b = await _sut.GenerateEmbeddingAsync("hello world", Provider());

        a.Should().Equal(b);
        a.Should().HaveCount(_sut.VectorSize);
    }

    [Fact]
    public async Task GenerateEmbeddingAsync_DifferentInputs_ProduceDifferentVectors()
    {
        var a = await _sut.GenerateEmbeddingAsync("alpha", Provider());
        var b = await _sut.GenerateEmbeddingAsync("beta", Provider());

        a.Should().NotBeEquivalentTo(b);
    }

    [Fact]
    public async Task GenerateEmbeddingAsync_NullText_UsesEmptyString()
    {
        var a = await _sut.GenerateEmbeddingAsync(null!, Provider());
        var b = await _sut.GenerateEmbeddingAsync(string.Empty, Provider());

        a.Should().Equal(b);
    }

    [Fact]
    public async Task GenerateEmbeddingAsync_ResultIsNormalized()
    {
        var vector = await _sut.GenerateEmbeddingAsync("normalize-me", Provider());
        var magnitude = MathF.Sqrt(vector.Sum(v => v * v));

        magnitude.Should().BeApproximately(1f, 0.0001f);
    }
}
