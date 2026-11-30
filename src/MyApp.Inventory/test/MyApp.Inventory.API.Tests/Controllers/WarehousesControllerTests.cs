using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using MyApp.Inventory.API.Controllers;
using MyApp.Inventory.Application.Contracts.DTOs;
using MyApp.Inventory.Application.Contracts.Services;
using MyApp.Inventory.Domain.Entities;
using MyApp.Shared.Domain.Caching;
using MyApp.Shared.Domain.Pagination;
using MyApp.Shared.Domain.Specifications;
using Xunit;

namespace MyApp.Inventory.API.Tests.Controllers;

public class WarehousesControllerTests
{
    private readonly Mock<IWarehouseService> _warehouseService = new();
    private readonly Mock<ICacheService> _cacheService = new();
    private readonly Mock<ILogger<WarehousesController>> _logger = new();
    private readonly WarehousesController _sut;

    public WarehousesControllerTests()
    {
        _sut = new WarehousesController(_warehouseService.Object, _logger.Object, _cacheService.Object);
        _sut.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
    }

    [Fact]
    public async Task GetAllWarehouses_NoQuery_Returns200()
    {
        var list = new List<WarehouseDto> { new(Guid.NewGuid()) { Name = "Main" } };
        _cacheService.Setup(c => c.GetStateAsync<IEnumerable<WarehouseDto>>("all_warehouses"))
            .ReturnsAsync((IEnumerable<WarehouseDto>?)null);
        _warehouseService.Setup(s => s.GetAllWarehousesAsync()).ReturnsAsync(list);

        var result = await _sut.GetAllWarehouses(new QuerySpec());

        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task GetWarehouseById_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        _warehouseService.Setup(s => s.GetWarehouseByIdAsync(id)).ReturnsAsync((WarehouseDto?)null);

        var result = await _sut.GetWarehouseById(id);

        result.Result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task GetWarehouseById_Found_ReturnsWarehouse()
    {
        var id = Guid.NewGuid();
        var dto = new WarehouseDto(id) { Name = "WH-1" };
        _warehouseService.Setup(s => s.GetWarehouseByIdAsync(id)).ReturnsAsync(dto);

        var result = await _sut.GetWarehouseById(id);

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(dto);
    }

    [Fact]
    public async Task ExportToXlsx_UsesServiceData_ReturnsFile()
    {
        var list = new List<WarehouseDto> { new(Guid.NewGuid()) { Name = "W" } };
        _cacheService.Setup(c => c.GetStateAsync<IEnumerable<WarehouseDto>>("all_warehouses")).ReturnsAsync(list);

        var result = await _sut.ExportToXlsx();

        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task ExportToPdf_ReturnsFile()
    {
        var list = new List<WarehouseDto> { new(Guid.NewGuid()) { Name = "W" } };
        _cacheService.Setup(c => c.GetStateAsync<IEnumerable<WarehouseDto>>("all_warehouses")).ReturnsAsync(list);

        var result = await _sut.ExportToPdf();

        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task GetAllWarehousesPaginated_ReturnsOk()
    {
        var page = new PaginatedResult<WarehouseDto>(
            new List<WarehouseDto> { new(Guid.NewGuid()) { Name = "Main" } },
            1, 10, 1);
        _warehouseService.Setup(s => s.GetAllWarehousesPaginatedAsync(1, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);

        var result = await _sut.GetAllWarehousesPaginated(1, 10);

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(page);
    }

    [Fact]
    public async Task Search_ReturnsOk()
    {
        var page = new PaginatedResult<WarehouseDto>([], 1, 10, 0);
        _warehouseService.Setup(s => s.QueryWarehousesAsync(It.IsAny<ISpecification<Warehouse>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);

        var result = await _sut.Search(new QuerySpec());

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(page);
    }

    [Fact]
    public async Task GetWarehouseByName_Found_ReturnsOk()
    {
        var dto = new WarehouseDto(Guid.NewGuid()) { Name = "Main" };
        _cacheService.Setup(c => c.GetStateAsync<WarehouseDto>("Warehouse-Name-Main")).ReturnsAsync((WarehouseDto?)null);
        _warehouseService.Setup(s => s.GetWarehouseByNameAsync("Main", It.IsAny<CancellationToken>())).ReturnsAsync(dto);
        _cacheService.Setup(c => c.SaveStateAsync("Warehouse-Name-Main", dto, It.IsAny<TimeSpan?>())).Returns(Task.CompletedTask);

        var result = await _sut.GetWarehouseByName("Main");

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(dto);
    }

    [Fact]
    public async Task GetWarehouseByName_NotFound_Returns404()
    {
        _cacheService.Setup(c => c.GetStateAsync<WarehouseDto>("Warehouse-Name-Missing")).ReturnsAsync((WarehouseDto?)null);
        _warehouseService.Setup(s => s.GetWarehouseByNameAsync("Missing", It.IsAny<CancellationToken>()))
            .ReturnsAsync((WarehouseDto?)null);

        var result = await _sut.GetWarehouseByName("Missing");

        result.Result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task CreateWarehouse_Success_ReturnsCreated()
    {
        var dto = new CreateUpdateWarehouseDto("New WH", "Loc A");
        var created = new WarehouseDto(Guid.NewGuid()) { Name = dto.Name, Location = dto.Location };
        _warehouseService.Setup(s => s.CreateWarehouseAsync(dto)).ReturnsAsync(created);

        var result = await _sut.CreateWarehouse(dto);

        result.Result.Should().BeOfType<CreatedAtActionResult>().Which.Value.Should().Be(created);
    }

    [Fact]
    public async Task CreateWarehouse_Conflict_ReturnsConflict()
    {
        var dto = new CreateUpdateWarehouseDto("Dup", "Loc");
        _warehouseService.Setup(s => s.CreateWarehouseAsync(dto))
            .ThrowsAsync(new InvalidOperationException("exists"));

        var result = await _sut.CreateWarehouse(dto);

        result.Result.Should().BeOfType<ConflictObjectResult>();
    }

    [Fact]
    public async Task UpdateWarehouse_Success_ReturnsOk()
    {
        var id = Guid.NewGuid();
        var dto = new CreateUpdateWarehouseDto("Updated", "Loc B");
        var updated = new WarehouseDto(id) { Name = dto.Name, Location = dto.Location };
        _warehouseService.Setup(s => s.UpdateWarehouseAsync(id, dto)).ReturnsAsync(updated);

        var result = await _sut.UpdateWarehouse(id, dto);

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(updated);
    }

    [Fact]
    public async Task UpdateWarehouse_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        var dto = new CreateUpdateWarehouseDto("Missing", "Loc");
        _warehouseService.Setup(s => s.UpdateWarehouseAsync(id, dto))
            .ThrowsAsync(new KeyNotFoundException("missing"));

        var result = await _sut.UpdateWarehouse(id, dto);

        result.Result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task DeleteWarehouse_Success_ReturnsNoContent()
    {
        var id = Guid.NewGuid();
        _warehouseService.Setup(s => s.DeleteWarehouseAsync(id)).Returns(Task.CompletedTask);

        var result = await _sut.DeleteWarehouse(id);

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task DeleteWarehouse_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        _warehouseService.Setup(s => s.DeleteWarehouseAsync(id))
            .ThrowsAsync(new KeyNotFoundException("missing"));

        var result = await _sut.DeleteWarehouse(id);

        result.Should().BeOfType<NotFoundObjectResult>();
    }
}