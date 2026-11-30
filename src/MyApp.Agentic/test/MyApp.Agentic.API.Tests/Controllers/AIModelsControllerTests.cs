using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Moq;
using MyApp.Agentic.API.Controllers;
using MyApp.Agentic.Application.Contracts.DTOs;
using MyApp.Agentic.Application.Contracts.Services;
using MyApp.Agentic.Domain.Agents;
using Xunit;

namespace MyApp.Agentic.API.Tests.Controllers;

public class AIModelsControllerTests
{
    [Fact]
    public async Task GetByProvider_ReturnsOkWithModels()
    {
        var providerId = Guid.NewGuid();
        var service = new Mock<IAIModelService>();
        service.Setup(s => s.ListByProviderAsync(providerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new AIModelDto(Guid.NewGuid(), providerId, "OpenAI", "GPT-5", "gpt-5", 8192, "chat", 0.7, 3, 2048, 1536, true, true, null, BotType.Chat, null)]);

        var controller = new AIModelsController(service.Object);
        var result = await controller.GetByProvider(providerId, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Create_WhenValidationFails_ReturnsBadRequest()
    {
        var providerId = Guid.NewGuid();
        var service = new Mock<IAIModelService>();
        service.Setup(s => s.CreateAsync(It.IsAny<CreateAIModelDto>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("invalid"));

        var controller = new AIModelsController(service.Object);
        var result = await controller.Create(new CreateAIModelDto(providerId, "GPT-5", "gpt-5", 8192, "chat"), CancellationToken.None);

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task GetById_NotFound()
    {
        var id = Guid.NewGuid();
        var service = new Mock<IAIModelService>();
        service.Setup(s => s.GetByIdAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync((AIModelDto?)null);
        var controller = new AIModelsController(service.Object);
        var result = await controller.GetById(id, CancellationToken.None);
        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task GetById_Found_ReturnsOk()
    {
        var id = Guid.NewGuid();
        var providerId = Guid.NewGuid();
        var model = new AIModelDto(id, providerId, "OpenAI", "GPT-5", "gpt-5", 8192, "chat", 0.7, 3, 2048, 1536, true, true, null, BotType.Chat, null);
        var service = new Mock<IAIModelService>();
        service.Setup(s => s.GetByIdAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(model);
        var controller = new AIModelsController(service.Object);

        var result = await controller.GetById(id, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(model);
    }

    [Fact]
    public async Task Create_Success_Returns201()
    {
        var providerId = Guid.NewGuid();
        var dto = new CreateAIModelDto(providerId, "GPT-5", "gpt-5", 8192, "chat");
        var created = new AIModelDto(Guid.NewGuid(), providerId, "OpenAI", "GPT-5", "gpt-5", 8192, "chat", 0.7, 3, 2048, 1536, true, true, null, BotType.Chat, null);
        var service = new Mock<IAIModelService>();
        service.Setup(s => s.CreateAsync(dto, It.IsAny<CancellationToken>())).ReturnsAsync(created);
        var controller = new AIModelsController(service.Object);

        var result = await controller.Create(dto, CancellationToken.None);

        result.Should().BeOfType<CreatedAtActionResult>().Which.Value.Should().Be(created);
    }

    [Fact]
    public async Task GetByProvider_ArgumentException_Returns400()
    {
        var providerId = Guid.Empty;
        var service = new Mock<IAIModelService>();
        service.Setup(s => s.ListByProviderAsync(providerId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ArgumentException("provider required"));
        var controller = new AIModelsController(service.Object);

        var result = await controller.GetByProvider(providerId, CancellationToken.None);

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Update_ArgumentException_Returns400()
    {
        var id = Guid.NewGuid();
        var dto = new UpdateAIModelDto(Guid.NewGuid(), "GPT-5", "gpt-5", 8192, "chat");
        var service = new Mock<IAIModelService>();
        service.Setup(s => s.UpdateAsync(id, dto, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ArgumentException("bad"));
        var controller = new AIModelsController(service.Object);

        var result = await controller.Update(id, dto, CancellationToken.None);

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task GetAll_ReturnsOk()
    {
        var service = new Mock<IAIModelService>();
        service.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var controller = new AIModelsController(service.Object);

        var result = await controller.GetAll(CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Update_ReturnsOk()
    {
        var id = Guid.NewGuid();
        var providerId = Guid.NewGuid();
        var dto = new UpdateAIModelDto(providerId, "GPT-5", "gpt-5", 8192, "chat");
        var updated = new AIModelDto(id, providerId, "OpenAI", "GPT-5", "gpt-5", 8192, "chat", 0.7, 3, 2048, 1536, true, true, null, BotType.Chat, null);
        var service = new Mock<IAIModelService>();
        service.Setup(s => s.UpdateAsync(id, dto, It.IsAny<CancellationToken>())).ReturnsAsync(updated);
        var controller = new AIModelsController(service.Object);

        var result = await controller.Update(id, dto, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(updated);
    }

    [Fact]
    public async Task Update_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        var dto = new UpdateAIModelDto(Guid.NewGuid(), "GPT-5", "gpt-5", 8192, "chat");
        var service = new Mock<IAIModelService>();
        service.Setup(s => s.UpdateAsync(id, dto, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("missing"));
        var controller = new AIModelsController(service.Object);

        var result = await controller.Update(id, dto, CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task Delete_ReturnsNoContent()
    {
        var id = Guid.NewGuid();
        var service = new Mock<IAIModelService>();
        service.Setup(s => s.DeleteAsync(id, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        var controller = new AIModelsController(service.Object);

        var result = await controller.Delete(id, CancellationToken.None);

        result.Should().BeOfType<NoContentResult>();
    }
}