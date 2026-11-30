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

public class ProjectTasksControllerTests
{
    private readonly Mock<IProjectTaskService> _service = new();
    private readonly ProjectTasksController _sut;

    public ProjectTasksControllerTests()
    {
        _sut = new ProjectTasksController(_service.Object, new Mock<ICacheService>().Object, new Mock<ILogger<ProjectTasksController>>().Object);
        _sut.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
    }

    private static ProjectTaskDto SampleTask(Guid? id = null) =>
        new(id ?? Guid.NewGuid())
        {
            ProjectId = Guid.NewGuid(),
            TaskNo = "T-1",
            Description = "Task",
            TaskType = "Posting",
            SortOrder = 1
        };

    [Fact]
    public async Task ExportToXlsx_ReturnsFile()
    {
        var projectId = Guid.NewGuid();
        _service.Setup(s => s.ListAsync(projectId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var result = await _sut.ExportToXlsx(projectId);
        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task ExportToPdf_ReturnsFile()
    {
        var projectId = Guid.NewGuid();
        _service.Setup(s => s.ListAsync(projectId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var result = await _sut.ExportToPdf(projectId);
        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task GetAll_ReturnsOk()
    {
        var projectId = Guid.NewGuid();
        _service.Setup(s => s.ListAsync(projectId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var result = await _sut.GetAll(projectId);
        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task GetTree_ReturnsOk()
    {
        var projectId = Guid.NewGuid();
        _service.Setup(s => s.GetTreeAsync(projectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ProjectTaskTreeNodeDto { Task = SampleTask(), Level = 0 }]);

        var result = await _sut.GetTree(projectId);

        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task GetById_NotFound()
    {
        var projectId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        _service.Setup(s => s.GetByIdAsync(projectId, taskId, It.IsAny<CancellationToken>())).ReturnsAsync((ProjectTaskDto?)null);
        var result = await _sut.GetById(projectId, taskId);
        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task GetById_Found_ReturnsOk()
    {
        var projectId = Guid.NewGuid();
        var task = SampleTask();
        _service.Setup(s => s.GetByIdAsync(projectId, task.Id, It.IsAny<CancellationToken>())).ReturnsAsync(task);

        var result = await _sut.GetById(projectId, task.Id);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(task);
    }

    [Fact]
    public async Task Create_ReturnsCreated()
    {
        var projectId = Guid.NewGuid();
        var dto = new CreateProjectTaskDto { TaskNo = "T-2", Description = "New", TaskType = ProjectTaskType.Posting };
        var created = SampleTask();
        _service.Setup(s => s.CreateAsync(projectId, dto, It.IsAny<CancellationToken>())).ReturnsAsync(created);

        var result = await _sut.Create(projectId, dto);

        result.Should().BeOfType<CreatedAtActionResult>().Which.Value.Should().Be(created);
    }

    [Fact]
    public async Task Create_InvalidOperation_ReturnsBadRequest()
    {
        var projectId = Guid.NewGuid();
        var dto = new CreateProjectTaskDto { TaskNo = "T-2", Description = "New" };
        _service.Setup(s => s.CreateAsync(projectId, dto, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("parent has lines"));

        var result = await _sut.Create(projectId, dto);

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Update_ReturnsOk()
    {
        var projectId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        var dto = new UpdateProjectTaskDto { TaskNo = "T-1", Description = "Updated" };
        var updated = SampleTask(taskId);
        _service.Setup(s => s.UpdateAsync(projectId, taskId, dto, It.IsAny<CancellationToken>())).ReturnsAsync(updated);

        var result = await _sut.Update(projectId, taskId, dto);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(updated);
    }

    [Fact]
    public async Task Update_NotFound_Returns404()
    {
        var projectId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        var dto = new UpdateProjectTaskDto { TaskNo = "T-1", Description = "Updated" };
        _service.Setup(s => s.UpdateAsync(projectId, taskId, dto, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NotFoundException("Task", taskId));

        var result = await _sut.Update(projectId, taskId, dto);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task Move_ReturnsOk()
    {
        var projectId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        var dto = new MoveProjectTaskDto { NewParentTaskId = null, SortOrder = 2 };
        var moved = SampleTask(taskId);
        _service.Setup(s => s.MoveAsync(projectId, taskId, dto, It.IsAny<CancellationToken>())).ReturnsAsync(moved);

        var result = await _sut.Move(projectId, taskId, dto);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(moved);
    }

    [Fact]
    public async Task Move_ArgumentException_ReturnsBadRequest()
    {
        var projectId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        var dto = new MoveProjectTaskDto();
        _service.Setup(s => s.MoveAsync(projectId, taskId, dto, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ArgumentException("cycle"));

        var result = await _sut.Move(projectId, taskId, dto);

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Delete_ReturnsNoContent()
    {
        var projectId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        _service.Setup(s => s.DeleteAsync(projectId, taskId, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var result = await _sut.Delete(projectId, taskId);

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task Delete_UnexpectedError_Returns500()
    {
        var projectId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        _service.Setup(s => s.DeleteAsync(projectId, taskId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("boom"));

        var result = await _sut.Delete(projectId, taskId);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
    }
}
