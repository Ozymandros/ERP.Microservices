using FluentAssertions;
using MyApp.Agentic.Application.AI;
using Xunit;

namespace MyApp.Agentic.Application.Tests;

public class ErpAgentSystemPromptTests
{
    [Fact]
    public void Compose_NullOrWhitespace_ReturnsBaseline()
    {
        ErpAgentSystemPrompt.Compose(null).Should().Be(ErpAgentSystemPrompt.Baseline);
        ErpAgentSystemPrompt.Compose("   ").Should().Be(ErpAgentSystemPrompt.Baseline);
    }

    [Fact]
    public void Compose_DefaultAssistantPhrase_ReturnsBaseline()
    {
        ErpAgentSystemPrompt.Compose("You are a helpful AI assistant.")
            .Should().Be(ErpAgentSystemPrompt.Baseline);
    }

    [Fact]
    public void Compose_CustomInstructions_AppendsToBaseline()
    {
        var result = ErpAgentSystemPrompt.Compose("Always confirm warehouse before reserving.");

        result.Should().StartWith(ErpAgentSystemPrompt.Baseline);
        result.Should().Contain("Additional agent instructions:");
        result.Should().Contain("Always confirm warehouse before reserving.");
    }
}
