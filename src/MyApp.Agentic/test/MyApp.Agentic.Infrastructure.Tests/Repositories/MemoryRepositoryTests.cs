using FluentAssertions;
using MyApp.Agentic.Domain.Memory;
using MyApp.Agentic.Infrastructure.Memory;
using MyApp.Agentic.Infrastructure.Tests.Helpers;
using Xunit;

namespace MyApp.Agentic.Infrastructure.Tests.Repositories;

public class MemoryRepositoryTests
{
    private sealed class StubEmbeddingGenerator : IMemoryEmbeddingGenerator
    {
        public int CallCount { get; private set; }
        public int VectorSize => 3;

        public Task<float[]> GenerateEmbeddingAsync(
            string text,
            MemoryEmbeddingProviderContext provider,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.FromResult(new float[] { 0.1f, 0.2f, 0.3f });
        }
    }

    private static MemoryEmbeddingProviderContext Provider() =>
        new("key", "https://api.openai.com", "text-embedding-3-small");

    [Fact]
    public async Task GetMessagesAsync_ReturnsChronologicalMessagesForSession()
    {
        await using var context = AgenticTestDbContextFactory.Create();
        var sessionId = Guid.NewGuid();
        var older = new AgentMemory(sessionId, MemoryRole.User, "first") { CreatedAt = DateTime.UtcNow.AddMinutes(-5) };
        var newer = new AgentMemory(sessionId, MemoryRole.Assistant, "second") { CreatedAt = DateTime.UtcNow };
        context.AgentMemories.AddRange(older, newer, new AgentMemory(Guid.NewGuid(), MemoryRole.User, "other"));
        await context.SaveChangesAsync();

        var sut = new MemoryRepository(context, new StubEmbeddingGenerator());

        var result = await sut.GetMessagesAsync(sessionId);

        result.Should().HaveCount(2);
        result[0].Content.Should().Be("first");
        result[1].Content.Should().Be("second");
    }

    [Fact]
    public async Task GetRecentMemoriesAsync_WithNonPositiveCount_ReturnsEmpty()
    {
        await using var context = AgenticTestDbContextFactory.Create();
        var sut = new MemoryRepository(context, new StubEmbeddingGenerator());

        var result = await sut.GetRecentMemoriesAsync(Guid.NewGuid(), 0);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task GetRecentMemoriesAsync_ReturnsNewestFirstLimited()
    {
        await using var context = AgenticTestDbContextFactory.Create();
        var sessionId = Guid.NewGuid();
        context.AgentMemories.AddRange(
            new AgentMemory(sessionId, MemoryRole.User, "old") { CreatedAt = DateTime.UtcNow.AddMinutes(-10) },
            new AgentMemory(sessionId, MemoryRole.User, "mid") { CreatedAt = DateTime.UtcNow.AddMinutes(-5) },
            new AgentMemory(sessionId, MemoryRole.Assistant, "new") { CreatedAt = DateTime.UtcNow });
        await context.SaveChangesAsync();

        var sut = new MemoryRepository(context, new StubEmbeddingGenerator());

        var result = (await sut.GetRecentMemoriesAsync(sessionId, 2)).ToList();

        result.Should().HaveCount(2);
        result[0].Content.Should().Be("new");
        result[1].Content.Should().Be("mid");
    }

    [Fact]
    public async Task SearchSimilarAsync_WithBlankQuery_ReturnsEmptyWithoutEmbedding()
    {
        await using var context = AgenticTestDbContextFactory.Create();
        var embedding = new StubEmbeddingGenerator();
        var sut = new MemoryRepository(context, embedding);

        var result = await sut.SearchSimilarAsync(Guid.NewGuid(), "   ", Provider());

        result.Should().BeEmpty();
        embedding.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task SearchSimilarAsync_WithNonPositiveTopK_ReturnsEmpty()
    {
        await using var context = AgenticTestDbContextFactory.Create();
        var embedding = new StubEmbeddingGenerator();
        var sut = new MemoryRepository(context, embedding);

        var result = await sut.SearchSimilarAsync(Guid.NewGuid(), "hello", Provider(), topK: 0);

        result.Should().BeEmpty();
        embedding.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task AddMemoriesAsync_WithoutEmbeddings_PersistsRows()
    {
        await using var context = AgenticTestDbContextFactory.Create();
        var sessionId = Guid.NewGuid();
        var memories = new[]
        {
            new AgentMemory(sessionId, MemoryRole.User, "hello"),
            new AgentMemory(sessionId, MemoryRole.Assistant, "hi")
        };
        var embedding = new StubEmbeddingGenerator();
        var sut = new MemoryRepository(context, embedding);

        await sut.AddMemoriesAsync(memories, Provider(), generateEmbeddings: false);

        context.AgentMemories.Should().HaveCount(2);
        embedding.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task AddMemoryAsync_EmptyBatch_DoesNothing()
    {
        await using var context = AgenticTestDbContextFactory.Create();
        var sut = new MemoryRepository(context, new StubEmbeddingGenerator());

        await sut.AddMemoriesAsync([], Provider(), generateEmbeddings: false);

        context.AgentMemories.Should().BeEmpty();
    }
}
