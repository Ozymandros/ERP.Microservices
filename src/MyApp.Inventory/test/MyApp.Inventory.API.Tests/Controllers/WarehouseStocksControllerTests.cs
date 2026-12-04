using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using MyApp.Inventory.API.Controllers;
using MyApp.Inventory.Application.Contracts.DTOs;
using MyApp.Inventory.Application.Contracts.Services;
using Xunit;

namespace MyApp.Inventory.API.Tests.Controllers;

public class WarehouseStocksControllerTests
{
    private readonly Mock<IWarehouseStockService> _stockService = new();
    private readonly Mock<ILogger<WarehouseStocksController>> _logger = new();
    private readonly WarehouseStocksController _sut;

    public WarehouseStocksControllerTests()
    {
        _sut = new WarehouseStocksController(_stockService.Object, _logger.Object);
    }

    [Fact]
    public async Task GetAll_ReturnsStocks()
    {
        var stocks = new List<WarehouseStockDto> { new(Guid.NewGuid()) { ProductId = Guid.NewGuid(), WarehouseId = Guid.NewGuid(), AvailableQuantity = 5 } };
        _stockService.Setup(s => s.GetAllWarehouseStocksAsync(It.IsAny<CancellationToken>())).ReturnsAsync(stocks);

        var result = await _sut.GetAll(CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(stocks);
    }

    [Fact]
    public async Task GetByProductAndWarehouse_NotFound_Returns404()
    {
        var productId = Guid.NewGuid();
        var warehouseId = Guid.NewGuid();
        _stockService.Setup(s => s.GetByProductAndWarehouseAsync(productId, warehouseId, It.IsAny<CancellationToken>())).ReturnsAsync((WarehouseStockDto?)null);

        var result = await _sut.GetByProductAndWarehouse(productId, warehouseId, CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task ExportToXlsx_ReturnsFile()
    {
        _stockService.Setup(s => s.GetAllWarehouseStocksAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<WarehouseStockDto> { new(Guid.NewGuid()) { ProductId = Guid.NewGuid(), WarehouseId = Guid.NewGuid(), AvailableQuantity = 1 } });

        var result = await _sut.ExportToXlsx(CancellationToken.None);

        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task ExportToPdf_ReturnsFile()
    {
        _stockService.Setup(s => s.GetAllWarehouseStocksAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<WarehouseStockDto> { new(Guid.NewGuid()) { ProductId = Guid.NewGuid(), WarehouseId = Guid.NewGuid(), AvailableQuantity = 1 } });

        var result = await _sut.ExportToPdf(CancellationToken.None);

        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task GetByProductAndWarehouse_Found_ReturnsOk()
    {
        var productId = Guid.NewGuid();
        var warehouseId = Guid.NewGuid();
        var stock = new WarehouseStockDto(Guid.NewGuid()) { ProductId = productId, WarehouseId = warehouseId, AvailableQuantity = 8 };
        _stockService.Setup(s => s.GetByProductAndWarehouseAsync(productId, warehouseId, It.IsAny<CancellationToken>())).ReturnsAsync(stock);

        var result = await _sut.GetByProductAndWarehouse(productId, warehouseId, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(stock);
    }

    [Fact]
    public async Task GetByProduct_ReturnsOk()
    {
        var productId = Guid.NewGuid();
        var stocks = new List<WarehouseStockDto> { new(Guid.NewGuid()) { ProductId = productId, WarehouseId = Guid.NewGuid(), AvailableQuantity = 3 } };
        _stockService.Setup(s => s.GetByProductIdAsync(productId, It.IsAny<CancellationToken>())).ReturnsAsync(stocks);

        var result = await _sut.GetByProduct(productId, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(stocks);
    }

    [Fact]
    public async Task GetByWarehouse_ReturnsOk()
    {
        var warehouseId = Guid.NewGuid();
        var stocks = new List<WarehouseStockDto> { new(Guid.NewGuid()) { ProductId = Guid.NewGuid(), WarehouseId = warehouseId, AvailableQuantity = 4 } };
        _stockService.Setup(s => s.GetByWarehouseIdAsync(warehouseId, It.IsAny<CancellationToken>())).ReturnsAsync(stocks);

        var result = await _sut.GetByWarehouse(warehouseId, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(stocks);
    }

    [Fact]
    public async Task GetProductAvailability_Found_ReturnsOk()
    {
        var productId = Guid.NewGuid();
        var availability = new StockAvailabilityDto { ProductId = productId, SKU = "SKU-1", ProductName = "Widget", TotalAvailable = 10 };
        _stockService.Setup(s => s.GetProductAvailabilityAsync(productId, It.IsAny<CancellationToken>())).ReturnsAsync(availability);

        var result = await _sut.GetProductAvailability(productId, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(availability);
    }

    [Fact]
    public async Task GetProductAvailability_NotFound_Returns404()
    {
        var productId = Guid.NewGuid();
        _stockService.Setup(s => s.GetProductAvailabilityAsync(productId, It.IsAny<CancellationToken>())).ReturnsAsync((StockAvailabilityDto?)null);

        var result = await _sut.GetProductAvailability(productId, CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task GetLowStock_ReturnsOk()
    {
        var stocks = new List<WarehouseStockDto> { new(Guid.NewGuid()) { ProductId = Guid.NewGuid(), WarehouseId = Guid.NewGuid(), AvailableQuantity = 1 } };
        _stockService.Setup(s => s.GetLowStockAsync(It.IsAny<CancellationToken>())).ReturnsAsync(stocks);

        var result = await _sut.GetLowStock(CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(stocks);
    }

    [Fact]
    public async Task ExportToXlsx_WhenServiceThrows_Returns500()
    {
        _stockService.Setup(s => s.GetAllWarehouseStocksAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new Exception("db down"));

        var result = await _sut.ExportToXlsx(CancellationToken.None);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(500);
    }

    [Fact]
    public async Task ExportToPdf_WhenServiceThrows_Returns500()
    {
        _stockService.Setup(s => s.GetAllWarehouseStocksAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new Exception("db down"));

        var result = await _sut.ExportToPdf(CancellationToken.None);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(500);
    }
}
