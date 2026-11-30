using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using MyApp.Agentic.API.Controllers;
using MyApp.Agentic.Application.Contracts.DTOs;
using MyApp.Agentic.Application.Contracts.Services;
using MyApp.Agentic.Domain.Agents;
using Xunit;

namespace MyApp.Agentic.API.Tests.Controllers;

public class AgentsControllerTests
{
    private readonly Mock<IAgentService> _service = new();
    private readonly AgentsController _sut;

    public AgentsControllerTests()
    {
        _sut = new AgentsController(_service.Object, new Mock<ILogger<AgentsController>>().Object);
    }

    [Fact]
    public async Task GetAll_ReturnsOk()
    {
        _service.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var result = await _sut.GetAll(CancellationToken.None);
        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task GetById_NotFound()
    {
        var id = Guid.NewGuid();
        _service.Setup(s => s.GetByIdAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync((AgentDto?)null);
        var result = await _sut.GetById(id, CancellationToken.None);
        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task GetById_Found_ReturnsOk()
    {
        var providerId = Guid.NewGuid();
        var modelId = Guid.NewGuid();
        var agent = new AgentDto(
            Guid.NewGuid(), "Bot", "desc", providerId, "prov", modelId, "model",
            BotType.Chat, "prompt", 0.7, 3, 2048, 1536, true, true, null, true, null);
        _service.Setup(s => s.GetByIdAsync(agent.Id, It.IsAny<CancellationToken>())).ReturnsAsync(agent);

        var result = await _sut.GetById(agent.Id, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(agent);
    }

    [Fact]
    public async Task GetAll_ServiceThrows_Returns500()
    {
        _service.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new Exception("boom"));

        var result = await _sut.GetAll(CancellationToken.None);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(500);
    }

    [Fact]
    public async Task Create_InvalidModel_Returns400()
    {
        _sut.ModelState.AddModelError("Name", "Required");

        var result = await _sut.Create(new CreateAgentDto("Bot", "desc", Guid.NewGuid(), Guid.NewGuid(), 0.7, "prompt", null), CancellationToken.None);

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Create_Returns201()
    {
        var providerId = Guid.NewGuid();
        var modelId = Guid.NewGuid();
        var dto = new CreateAgentDto("Bot", "desc", providerId, modelId, 0.7, "prompt", null);
        var created = new AgentDto(
            Guid.NewGuid(), "Bot", "desc", providerId, "prov", modelId, "model",
            BotType.Chat, "prompt", 0.7, 3, 2048, 1536, true, true, null, true, null);
        _service.Setup(s => s.CreateAsync(dto, It.IsAny<CancellationToken>())).ReturnsAsync(created);
        var result = await _sut.Create(dto, CancellationToken.None);
        result.Should().BeOfType<CreatedAtActionResult>();
    }

    [Fact]
    public async Task Update_ReturnsOk()
    {
        var id = Guid.NewGuid();
        var providerId = Guid.NewGuid();
        var modelId = Guid.NewGuid();
        var dto = new UpdateAgentDto("Bot", "desc", providerId, modelId, 0.5, "prompt");
        var updated = new AgentDto(
            id, "Bot", "desc", providerId, "prov", modelId, "model",
            BotType.Chat, "prompt", 0.5, 3, 2048, 1536, true, true, null, true, null);
        _service.Setup(s => s.UpdateAsync(id, dto, It.IsAny<CancellationToken>())).ReturnsAsync(updated);

        var result = await _sut.Update(id, dto, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(updated);
    }

    [Fact]
    public async Task Update_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        var dto = new UpdateAgentDto("Bot", "desc", Guid.NewGuid(), Guid.NewGuid(), 0.5, "prompt");
        _service.Setup(s => s.UpdateAsync(id, dto, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("missing"));

        var result = await _sut.Update(id, dto, CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task Delete_ReturnsNoContent()
    {
        var id = Guid.NewGuid();
        _service.Setup(s => s.DeleteAsync(id, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var result = await _sut.Delete(id, CancellationToken.None);

        result.Should().BeOfType<NoContentResult>();
    }
}