using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using Moq;
using MyApp.Auth.API.Controllers;
using MyApp.Auth.Application.Contracts;
using MyApp.Auth.Application.Contracts.DTOs;
using MyApp.Auth.Domain.Specifications;
using MyApp.Auth.Infrastructure.Services;
using MyApp.Shared.Domain.Caching;
using MyApp.Shared.Domain.Pagination;
using MyApp.Shared.Domain.Security;
using Xunit;

namespace MyApp.Auth.API.Tests;

public class PermissionsControllerTests
{
    private readonly Mock<IPermissionService> _permissionServiceMock;
    private readonly Mock<ICacheService> _cacheServiceMock;
    private readonly Mock<IJwtTokenProvider> _jwtTokenProviderMock;
    private readonly Mock<ILogSanitizer> _logSanitizerMock;
    private readonly Mock<ILogger<PermissionsController>> _loggerMock;
    private readonly PermissionsController _controller;

    public PermissionsControllerTests()
    {
        _permissionServiceMock = new Mock<IPermissionService>();
        _cacheServiceMock = new Mock<ICacheService>();
        _jwtTokenProviderMock = new Mock<IJwtTokenProvider>();
        _logSanitizerMock = new Mock<ILogSanitizer>();
        _loggerMock = new Mock<ILogger<PermissionsController>>();

        _controller = new PermissionsController(
            _permissionServiceMock.Object,
            _cacheServiceMock.Object,
            _jwtTokenProviderMock.Object,
            _logSanitizerMock.Object,
            _loggerMock.Object);

        // Setup HttpContext
        var httpContext = new DefaultHttpContext();
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = httpContext
        };
    }

    [Fact]
    public async Task ExportToXlsx_ReturnsFile()
    {
        var permissions = new List<PermissionDto> { new(Guid.NewGuid()) { Module = "Sales", Action = "Read" } };
        _cacheServiceMock.Setup(x => x.GetStateAsync<IEnumerable<PermissionDto>>("all_permissions"))
            .ReturnsAsync(permissions);

        var result = await _controller.ExportToXlsx();

        Assert.IsType<FileContentResult>(result);
    }

    [Fact]
    public async Task ExportToPdf_ReturnsFile()
    {
        var permissions = new List<PermissionDto> { new(Guid.NewGuid()) { Module = "Sales", Action = "Read" } };
        _cacheServiceMock.Setup(x => x.GetStateAsync<IEnumerable<PermissionDto>>("all_permissions"))
            .ReturnsAsync(permissions);

        var result = await _controller.ExportToPdf();

        Assert.IsType<FileContentResult>(result);
    }

    [Fact]
    public async Task GetAll_WithoutQueryParams_ShouldReturnAllFromCache()
    {
        // Arrange
        var permissions = new List<PermissionDto> { new(Guid.NewGuid()) { Module = "Module", Action = "Action", Description = "Desc" } };
        _cacheServiceMock.Setup(x => x.GetStateAsync<IEnumerable<PermissionDto>>("all_permissions"))
            .ReturnsAsync(permissions);

        // Act
        var result = await _controller.GetAll(new QuerySpec());

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        var returnedPermissions = Assert.IsAssignableFrom<IEnumerable<PermissionDto>>(okResult.Value);
        Assert.Single(returnedPermissions);
        _permissionServiceMock.Verify(x => x.QueryPermissionsAsync(It.IsAny<PermissionQuerySpec>()), Times.Never);
    }

    [Fact]
    public async Task GetAll_WithQueryParams_ShouldCallQueryPermissionsAsync()
    {
        // Arrange
        var querySpec = new QuerySpec();
        // Manually add a query parameter to HttpContext
        _controller.Request.Query = new QueryCollection(new Dictionary<string, StringValues>
        {
            { "SearchTerm", "test" }
        });

        var paginatedResult = new PaginatedResult<PermissionDto>(
            new List<PermissionDto>(), 1, 10, 0);

        _permissionServiceMock.Setup(x => x.QueryPermissionsAsync(It.IsAny<PermissionQuerySpec>()))
            .ReturnsAsync(paginatedResult);

        // Act
        var result = await _controller.GetAll(querySpec);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.IsType<PaginatedResult<PermissionDto>>(okResult.Value);
        _permissionServiceMock.Verify(x => x.QueryPermissionsAsync(It.IsAny<PermissionQuerySpec>()), Times.Once);
    }

    [Fact]
    public async Task Search_ShouldBindFiltersAndCallQueryPermissionsAsync()
    {
        // Arrange
        var querySpec = new QuerySpec();
        _controller.Request.Query = new QueryCollection(new Dictionary<string, StringValues>
        {
            { "Module", "Users" }
        });

        var paginatedResult = new PaginatedResult<PermissionDto>(
            new List<PermissionDto>(), 1, 10, 0);

        _permissionServiceMock.Setup(x => x.QueryPermissionsAsync(It.IsAny<PermissionQuerySpec>()))
            .ReturnsAsync(paginatedResult);

        // Act
        var result = await _controller.Search(querySpec);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        Assert.IsType<PaginatedResult<PermissionDto>>(okResult.Value);
        
        _permissionServiceMock.Verify(x => x.QueryPermissionsAsync(It.Is<PermissionQuerySpec>(s =>
            s.Query.Filters != null
            && s.Query.Filters.ContainsKey("Module")
            && s.Query.Filters.GetValueOrDefault("Module") == "Users"
        )), Times.Once);
    }

    [Fact]
    public async Task GetAllPaginated_ReturnsOk()
    {
        var page = new PaginatedResult<PermissionDto>(
            new List<PermissionDto> { new(Guid.NewGuid()) { Module = "Users", Action = "Read" } },
            1, 10, 1);
        _permissionServiceMock.Setup(x => x.GetAllPermissionsPaginatedAsync(1, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);

        var result = await _controller.GetAllPaginated(1, 10);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(page, ok.Value);
    }

    [Fact]
    public async Task GetById_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        _cacheServiceMock.Setup(x => x.GetStateAsync<PermissionDto>($"Permission-{id}"))
            .ReturnsAsync((PermissionDto?)null);
        _permissionServiceMock.Setup(x => x.GetPermissionByIdAsync(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PermissionDto?)null);

        var result = await _controller.GetById(id);

        Assert.IsType<NotFoundObjectResult>(result.Result);
    }

    [Fact]
    public async Task GetById_Exists_ReturnsOkAndCaches()
    {
        var id = Guid.NewGuid();
        var dto = new PermissionDto(id) { Module = "Users", Action = "Read" };
        _cacheServiceMock.Setup(x => x.GetStateAsync<PermissionDto>($"Permission-{id}"))
            .ReturnsAsync((PermissionDto?)null);
        _permissionServiceMock.Setup(x => x.GetPermissionByIdAsync(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(dto);
        _cacheServiceMock.Setup(x => x.SaveStateAsync($"Permission-{id}", dto, It.IsAny<TimeSpan?>()))
            .Returns(Task.CompletedTask);

        var result = await _controller.GetById(id);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(dto, ok.Value);
    }

    [Fact]
    public async Task GetByModuleAction_NotFound_Returns404()
    {
        _cacheServiceMock.Setup(x => x.GetStateAsync<PermissionDto>("Permission-Users-Read"))
            .ReturnsAsync((PermissionDto?)null);
        _permissionServiceMock.Setup(x => x.GetPermissionByModuleActionAsync("Users", "Read", It.IsAny<CancellationToken>()))
            .ReturnsAsync((PermissionDto?)null);

        var result = await _controller.GetByModuleAction("Users", "Read");

        Assert.IsType<NotFoundObjectResult>(result.Result);
    }

    [Fact]
    public async Task Create_Success_ReturnsCreated()
    {
        var createDto = new CreatePermissionDto("Users", "Write", "desc");
        var created = new PermissionDto(Guid.NewGuid()) { Module = "Users", Action = "Write" };
        _permissionServiceMock.Setup(x => x.CreatePermissionAsync(createDto)).ReturnsAsync(created);
        _cacheServiceMock.Setup(x => x.RemoveStateAsync("all_permissions")).Returns(Task.CompletedTask);

        var result = await _controller.Create(createDto);

        Assert.IsType<CreatedAtActionResult>(result.Result);
    }

    [Fact]
    public async Task Create_Duplicate_ReturnsConflict()
    {
        var createDto = new CreatePermissionDto("Users", "Write");
        _permissionServiceMock.Setup(x => x.CreatePermissionAsync(createDto)).ReturnsAsync((PermissionDto?)null);

        var result = await _controller.Create(createDto);

        Assert.IsType<ConflictObjectResult>(result.Result);
    }

    [Fact]
    public async Task Update_Success_ReturnsNoContent()
    {
        var id = Guid.NewGuid();
        var updateDto = new UpdatePermissionDto("Users", "Read", "updated");
        _permissionServiceMock.Setup(x => x.UpdatePermissionAsync(id, updateDto)).ReturnsAsync(true);
        _cacheServiceMock.Setup(x => x.RemoveStateAsync(It.IsAny<string>())).Returns(Task.CompletedTask);

        var result = await _controller.Update(id, updateDto);

        Assert.IsType<NoContentResult>(result);
    }

    [Fact]
    public async Task Update_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        var updateDto = new UpdatePermissionDto("Users", "Read");
        _permissionServiceMock.Setup(x => x.UpdatePermissionAsync(id, updateDto)).ReturnsAsync(false);

        var result = await _controller.Update(id, updateDto);

        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task Delete_Success_ReturnsNoContent()
    {
        var id = Guid.NewGuid();
        _permissionServiceMock.Setup(x => x.DeletePermissionAsync(id)).ReturnsAsync(true);
        _cacheServiceMock.Setup(x => x.RemoveStateAsync(It.IsAny<string>())).Returns(Task.CompletedTask);

        var result = await _controller.Delete(id);

        Assert.IsType<NoContentResult>(result);
    }

    [Fact]
    public async Task Delete_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        _permissionServiceMock.Setup(x => x.DeletePermissionAsync(id)).ReturnsAsync(false);

        var result = await _controller.Delete(id);

        Assert.IsType<NotFoundObjectResult>(result);
    }
}
