using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using MyApp.Projects.API.Controllers;
using MyApp.Projects.Application.Contracts.DTOs;
using MyApp.Projects.Application.Contracts.Services;
using MyApp.Shared.Domain.Caching;
using Xunit;

namespace MyApp.Projects.API.Tests.Controllers;

public class ResourceGroupsControllerTests
{
    private readonly Mock<IResourceService> _service = new();
    private readonly ResourceGroupsController _sut;

    public ResourceGroupsControllerTests()
    {
        _sut = new ResourceGroupsController(
            _service.Object,
            new Mock<ICacheService>().Object,
            new Mock<ILogger<ResourceGroupsController>>().Object);
        _sut.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
    }

    private static ResourceGroupDto Sample(Guid? id = null) =>
        new(id ?? Guid.NewGuid()) { Code = "CONS", Name = "Consultants" };

    [Fact]
    public async Task ExportToXlsx_ReturnsFile()
    {
        _service.Setup(s => s.ListGroupsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Sample()]);
        var result = await _sut.ExportToXlsx();
        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task ExportToPdf_ReturnsFile()
    {
        _service.Setup(s => s.ListGroupsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Sample()]);
        var result = await _sut.ExportToPdf();
        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task GetAll_ReturnsOk()
    {
        _service.Setup(s => s.ListGroupsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Sample()]);
        var result = await _sut.GetAll();
        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task GetById_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        _service.Setup(s => s.GetGroupByIdAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync((ResourceGroupDto?)null);
        var result = await _sut.GetById(id);
        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task GetById_Exists_ReturnsOk()
    {
        var group = Sample();
        _service.Setup(s => s.GetGroupByIdAsync(group.Id, It.IsAny<CancellationToken>())).ReturnsAsync(group);
        var result = await _sut.GetById(group.Id);
        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(group);
    }

    [Fact]
    public async Task Create_Returns201()
    {
        var dto = new CreateUpdateResourceGroupDto { Code = "CONS", Name = "Consultants" };
        var created = Sample();
        _service.Setup(s => s.CreateGroupAsync(dto, It.IsAny<CancellationToken>())).ReturnsAsync(created);
        var result = await _sut.Create(dto);
        result.Should().BeOfType<CreatedAtActionResult>();
    }

    [Fact]
    public async Task Update_ReturnsOk()
    {
        var id = Guid.NewGuid();
        var dto = new CreateUpdateResourceGroupDto { Code = "CONS", Name = "Updated" };
        var updated = Sample(id) with { Name = "Updated" };
        _service.Setup(s => s.UpdateGroupAsync(id, dto, It.IsAny<CancellationToken>())).ReturnsAsync(updated);
        var result = await _sut.Update(id, dto);
        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Delete_Returns204()
    {
        var id = Guid.NewGuid();
        _service.Setup(s => s.DeleteGroupAsync(id, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        var result = await _sut.Delete(id);
        result.Should().BeOfType<NoContentResult>();
    }
}