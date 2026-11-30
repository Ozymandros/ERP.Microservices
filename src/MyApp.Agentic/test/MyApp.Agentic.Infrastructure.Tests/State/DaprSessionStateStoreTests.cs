using Dapr.Client;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MyApp.Agentic.Infrastructure.State;
using Xunit;

namespace MyApp.Agentic.Infrastructure.Tests.State;

public class DaprSessionStateStoreTests
{
    private readonly Mock<DaprClient> _dapr = new();
    private readonly DaprSessionStateStore _sut;

    public DaprSessionStateStoreTests()
    {
        _sut = new DaprSessionStateStore(_dapr.Object, NullLogger<DaprSessionStateStore>.Instance);
    }

    [Fact]
    public async Task GetSessionAsync_WhenStateExists_ReturnsSession()
    {
        var agentId = Guid.NewGuid();
        var session = new SessionState { AgentId = agentId, UserId = "u1", SessionId = Guid.NewGuid() };
        _dapr.Setup(c => c.GetStateAsync<SessionState>(
                "statestore",
                $"agent-session:{agentId}:u1",
                It.IsAny<ConsistencyMode?>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var result = await _sut.GetSessionAsync(agentId, "u1");

        result.Should().BeSameAs(session);
    }

    [Fact]
    public async Task GetSessionAsync_WhenDaprThrows_ReturnsNull()
    {
        var agentId = Guid.NewGuid();
        _dapr.Setup(c => c.GetStateAsync<SessionState>(
                "statestore",
                It.IsAny<string>(),
                It.IsAny<ConsistencyMode?>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("dapr down"));

        var result = await _sut.GetSessionAsync(agentId, "u1");

        result.Should().BeNull();
    }

    [Fact]
    public async Task SaveSessionAsync_PersistsAndUpdatesLastUpdated()
    {
        var session = new SessionState
        {
            SessionId = Guid.NewGuid(),
            AgentId = Guid.NewGuid(),
            UserId = "u1",
            LastUpdated = DateTime.UtcNow.AddHours(-1)
        };
        SessionState? saved = null;
        _dapr.Setup(c => c.SaveStateAsync(
                "statestore",
                $"agent-session:{session.AgentId}:u1",
                It.IsAny<SessionState>(),
                It.IsAny<StateOptions>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .Callback<string, string, SessionState, StateOptions, IReadOnlyDictionary<string, string>, CancellationToken>(
                (_, _, s, _, _, _) => saved = s)
            .Returns(Task.CompletedTask);

        await _sut.SaveSessionAsync(session);

        saved.Should().NotBeNull();
        saved!.LastUpdated.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task SaveSessionAsync_WhenDaprThrows_Rethrows()
    {
        var session = new SessionState { AgentId = Guid.NewGuid(), UserId = "u1" };
        _dapr.Setup(c => c.SaveStateAsync(
                "statestore",
                It.IsAny<string>(),
                It.IsAny<SessionState>(),
                It.IsAny<StateOptions>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("save failed"));

        var act = () => _sut.SaveSessionAsync(session);

        await act.Should().ThrowAsync<Exception>().WithMessage("save failed");
    }

    [Fact]
    public async Task AppendMessageAsync_WhenNoSession_CreatesAndSaves()
    {
        var agentId = Guid.NewGuid();
        _dapr.Setup(c => c.GetStateAsync<SessionState>(
                "statestore",
                $"agent-session:{agentId}:u1",
                It.IsAny<ConsistencyMode?>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((SessionState?)null!);

        SessionState? saved = null;
        _dapr.Setup(c => c.SaveStateAsync(
                "statestore",
                $"agent-session:{agentId}:u1",
                It.IsAny<SessionState>(),
                It.IsAny<StateOptions>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .Callback<string, string, SessionState, StateOptions, IReadOnlyDictionary<string, string>, CancellationToken>(
                (_, _, s, _, _, _) => saved = s)
            .Returns(Task.CompletedTask);

        var message = new ConversationMessage { Role = "user", Content = "hi", Timestamp = DateTime.UtcNow };
        await _sut.AppendMessageAsync(agentId, "u1", message);

        saved.Should().NotBeNull();
        saved!.AgentId.Should().Be(agentId);
        saved.UserId.Should().Be("u1");
        saved.Messages.Should().ContainSingle(m => m.Content == "hi");
    }

    [Fact]
    public async Task AppendMessageAsync_WhenSessionExists_AppendsMessage()
    {
        var agentId = Guid.NewGuid();
        var existing = new SessionState
        {
            SessionId = Guid.NewGuid(),
            AgentId = agentId,
            UserId = "u1",
            Messages = [new ConversationMessage { Role = "assistant", Content = "hello" }]
        };
        _dapr.Setup(c => c.GetStateAsync<SessionState>(
                "statestore",
                $"agent-session:{agentId}:u1",
                It.IsAny<ConsistencyMode?>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        SessionState? saved = null;
        _dapr.Setup(c => c.SaveStateAsync(
                "statestore",
                $"agent-session:{agentId}:u1",
                It.IsAny<SessionState>(),
                It.IsAny<StateOptions>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .Callback<string, string, SessionState, StateOptions, IReadOnlyDictionary<string, string>, CancellationToken>(
                (_, _, s, _, _, _) => saved = s)
            .Returns(Task.CompletedTask);

        await _sut.AppendMessageAsync(agentId, "u1", new ConversationMessage { Role = "user", Content = "next" });

        saved!.Messages.Should().HaveCount(2);
        saved.Messages[^1].Content.Should().Be("next");
    }

    [Fact]
    public async Task DeleteSessionAsync_CallsDaprDelete()
    {
        var agentId = Guid.NewGuid();
        _dapr.Setup(c => c.DeleteStateAsync(
                "statestore",
                $"agent-session:{agentId}:u1",
                It.IsAny<StateOptions>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        await _sut.DeleteSessionAsync(agentId, "u1");

        _dapr.Verify(c => c.DeleteStateAsync(
            "statestore",
            $"agent-session:{agentId}:u1",
            It.IsAny<StateOptions>(),
            It.IsAny<IReadOnlyDictionary<string, string>>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteSessionAsync_WhenDaprThrows_DoesNotRethrow()
    {
        var agentId = Guid.NewGuid();
        _dapr.Setup(c => c.DeleteStateAsync(
                "statestore",
                It.IsAny<string>(),
                It.IsAny<StateOptions>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("delete failed"));

        var act = () => _sut.DeleteSessionAsync(agentId, "u1");

        await act.Should().NotThrowAsync();
    }
}
