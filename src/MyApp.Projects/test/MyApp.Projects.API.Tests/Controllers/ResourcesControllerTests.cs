using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using MyApp.Projects.API.Controllers;
using MyApp.Projects.Application.Contracts.DTOs;
using MyApp.Projects.Application.Contracts.Services;
using MyApp.Shared.Domain.Caching;
using MyApp.Shared.Domain.Pagination;
using Xunit;

namespace MyApp.Projects.API.Tests.Controllers;

public class ResourcesControllerTests
{
    private readonly Mock<IResourceService> _service = new();
    private readonly Mock<ICacheService> _cache = new();
    private readonly ResourcesController _sut;

    public ResourcesControllerTests()
    {
        _sut = new ResourcesController(_service.Object, _cache.Object, new Mock<ILogger<ResourcesController>>().Object);
        _sut.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
    }

    [Fact]
    public async Task ExportToXlsx_ReturnsFile()
    {
        _service.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var result = await _sut.ExportToXlsx();
        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task ExportToPdf_ReturnsFile()
    {
        _service.Setup(s => s.ListAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ResourceDto(Guid.NewGuid()) { ResourceNo = "R1", Name = "Consultant" }]);
        var result = await _sut.ExportToPdf();
        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task GetAll_CacheMiss_CallsService()
    {
        _cache.Setup(c => c.GetStateAsync<List<ResourceDto>>("all_project_resources")).ReturnsAsync((List<ResourceDto>?)null);
        _service.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var result = await _sut.GetAll(new QuerySpec());
        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task GetById_NotFound()
    {
        var id = Guid.NewGuid();
        _service.Setup(s => s.GetByIdAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync((ResourceDto?)null);
        var result = await _sut.GetById(id);
        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task GetById_Found_ReturnsOk()
    {
        var resource = new ResourceDto(Guid.NewGuid()) { ResourceNo = "R1", Name = "Consultant" };
        _service.Setup(s => s.GetByIdAsync(resource.Id, It.IsAny<CancellationToken>())).ReturnsAsync(resource);

        var result = await _sut.GetById(resource.Id);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(resource);
    }

    [Fact]
    public async Task GetAll_CacheHit_ReturnsCached()
    {
        var cached = new List<ResourceDto> { new(Guid.NewGuid()) { ResourceNo = "R1", Name = "Cached" } };
        _cache.Setup(c => c.GetStateAsync<List<ResourceDto>>("all_project_resources")).ReturnsAsync(cached);

        var result = await _sut.GetAll(new QuerySpec());

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(cached);
        _service.Verify(s => s.ListAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Delete_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        _service.Setup(s => s.DeleteAsync(id, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new MyApp.Shared.Domain.Exceptions.NotFoundException("Resource", id));

        var result = await _sut.Delete(id);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task Create_ReturnsCreated()
    {
        var dto = new CreateUpdateResourceDto { ResourceNo = "R1", Name = "Consultant", BaseUnitOfMeasure = "HOUR" };
        var created = new ResourceDto(Guid.NewGuid()) { ResourceNo = "R1", Name = "Consultant" };
        _service.Setup(s => s.CreateAsync(dto, It.IsAny<CancellationToken>())).ReturnsAsync(created);
        _cache.Setup(c => c.RemoveStateAsync("all_project_resources")).Returns(Task.CompletedTask);

        var result = await _sut.Create(dto);

        result.Should().BeOfType<CreatedAtActionResult>().Which.Value.Should().Be(created);
    }

    [Fact]
    public async Task Update_ReturnsOk()
    {
        var id = Guid.NewGuid();
        var dto = new CreateUpdateResourceDto { ResourceNo = "R1", Name = "Updated", BaseUnitOfMeasure = "HOUR" };
        var updated = new ResourceDto(id) { ResourceNo = "R1", Name = "Updated" };
        _service.Setup(s => s.UpdateAsync(id, dto, It.IsAny<CancellationToken>())).ReturnsAsync(updated);
        _cache.Setup(c => c.RemoveStateAsync("all_project_resources")).Returns(Task.CompletedTask);

        var result = await _sut.Update(id, dto);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(updated);
    }

    [Fact]
    public async Task Delete_ReturnsNoContent()
    {
        var id = Guid.NewGuid();
        _service.Setup(s => s.DeleteAsync(id, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _cache.Setup(c => c.RemoveStateAsync("all_project_resources")).Returns(Task.CompletedTask);

        var result = await _sut.Delete(id);

        result.Should().BeOfType<NoContentResult>();
    }
}