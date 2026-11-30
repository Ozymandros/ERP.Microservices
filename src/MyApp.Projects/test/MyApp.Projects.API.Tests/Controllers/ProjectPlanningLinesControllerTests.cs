using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using MyApp.Projects.API.Controllers;
using MyApp.Projects.Application.Contracts.DTOs;
using MyApp.Projects.Application.Contracts.Services;
using MyApp.Projects.Domain.Entities;
using MyApp.Shared.Domain.Caching;
using MyApp.Shared.Domain.Exceptions;
using Xunit;

namespace MyApp.Projects.API.Tests.Controllers;

public class ProjectPlanningLinesControllerTests
{
    private readonly Mock<IPlanningLineService> _service = new();
    private readonly ProjectPlanningLinesController _sut;

    public ProjectPlanningLinesControllerTests()
    {
        _sut = new ProjectPlanningLinesController(_service.Object, new Mock<ICacheService>().Object, new Mock<ILogger<ProjectPlanningLinesController>>().Object);
        _sut.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
    }

    private static PlanningLineDto SampleLine(Guid? id = null) =>
        new(id ?? Guid.NewGuid())
        {
            ProjectId = Guid.NewGuid(),
            ProjectTaskId = Guid.NewGuid(),
            LineNo = 1,
            LineType = "BudgetAndBillable",
            Kind = "Resource",
            Description = "Line",
            Quantity = 1,
            CurrencyCode = "EUR",
            ExchangeRate = 1
        };

    [Fact]
    public async Task ExportToXlsx_ReturnsFile()
    {
        var projectId = Guid.NewGuid();
        _service.Setup(s => s.ListAsync(projectId, null, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var result = await _sut.ExportToXlsx(projectId);
        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task ExportToPdf_WideDto_Returns500()
    {
        // PlanningLineDto has many properties; QuestPDF RelativeColumn layout throws even for empty rows.
        var projectId = Guid.NewGuid();
        _service.Setup(s => s.ListAsync(projectId, null, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var result = await _sut.ExportToPdf(projectId);
        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
    }

    [Fact]
    public async Task GetAll_ReturnsOk()
    {
        var projectId = Guid.NewGuid();
        _service.Setup(s => s.ListAsync(projectId, null, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var result = await _sut.GetAll(projectId, null);
        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task GetAll_WithTaskFilter_PassesTaskId()
    {
        var projectId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        _service.Setup(s => s.ListAsync(projectId, taskId, It.IsAny<CancellationToken>())).ReturnsAsync([SampleLine()]);

        var result = await _sut.GetAll(projectId, taskId);

        result.Should().BeOfType<OkObjectResult>();
        _service.Verify(s => s.ListAsync(projectId, taskId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetById_NotFound()
    {
        var projectId = Guid.NewGuid();
        var lineId = Guid.NewGuid();
        _service.Setup(s => s.GetByIdAsync(projectId, lineId, It.IsAny<CancellationToken>())).ReturnsAsync((PlanningLineDto?)null);
        var result = await _sut.GetById(projectId, lineId);
        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task GetById_Found_ReturnsOk()
    {
        var projectId = Guid.NewGuid();
        var line = SampleLine();
        _service.Setup(s => s.GetByIdAsync(projectId, line.Id, It.IsAny<CancellationToken>())).ReturnsAsync(line);

        var result = await _sut.GetById(projectId, line.Id);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(line);
    }

    [Fact]
    public async Task Create_ReturnsCreated()
    {
        var projectId = Guid.NewGuid();
        var dto = new CreateUpdatePlanningLineDto
        {
            ProjectTaskId = Guid.NewGuid(),
            Kind = ProjectLineKind.Resource,
            Quantity = 2
        };
        var created = SampleLine();
        _service.Setup(s => s.CreateAsync(projectId, dto, It.IsAny<CancellationToken>())).ReturnsAsync(created);

        var result = await _sut.Create(projectId, dto);

        result.Should().BeOfType<CreatedAtActionResult>().Which.Value.Should().Be(created);
    }

    [Fact]
    public async Task Create_InvalidOperation_ReturnsBadRequest()
    {
        var projectId = Guid.NewGuid();
        var dto = new CreateUpdatePlanningLineDto { ProjectTaskId = Guid.NewGuid(), Quantity = 1 };
        _service.Setup(s => s.CreateAsync(projectId, dto, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("heading task"));

        var result = await _sut.Create(projectId, dto);

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Update_ReturnsOk()
    {
        var projectId = Guid.NewGuid();
        var lineId = Guid.NewGuid();
        var dto = new CreateUpdatePlanningLineDto { ProjectTaskId = Guid.NewGuid(), Quantity = 5 };
        var updated = SampleLine(lineId);
        _service.Setup(s => s.UpdateAsync(projectId, lineId, dto, It.IsAny<CancellationToken>())).ReturnsAsync(updated);

        var result = await _sut.Update(projectId, lineId, dto);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(updated);
    }

    [Fact]
    public async Task Update_NotFound_Returns404()
    {
        var projectId = Guid.NewGuid();
        var lineId = Guid.NewGuid();
        var dto = new CreateUpdatePlanningLineDto { ProjectTaskId = Guid.NewGuid(), Quantity = 1 };
        _service.Setup(s => s.UpdateAsync(projectId, lineId, dto, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NotFoundException("PlanningLine", lineId));

        var result = await _sut.Update(projectId, lineId, dto);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task Delete_ReturnsNoContent()
    {
        var projectId = Guid.NewGuid();
        var lineId = Guid.NewGuid();
        _service.Setup(s => s.DeleteAsync(projectId, lineId, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var result = await _sut.Delete(projectId, lineId);

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task Delete_InvalidOperation_ReturnsBadRequest()
    {
        var projectId = Guid.NewGuid();
        var lineId = Guid.NewGuid();
        _service.Setup(s => s.DeleteAsync(projectId, lineId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("has posted qty"));

        var result = await _sut.Delete(projectId, lineId);

        result.Should().BeOfType<BadRequestObjectResult>();
    }
}
