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

public class ProductsControllerTests
{
    private readonly Mock<IProductService> _productService = new();
    private readonly Mock<ICacheService> _cacheService = new();
    private readonly Mock<ILogger<ProductsController>> _logger = new();
    private readonly ProductsController _sut;

    public ProductsControllerTests()
    {
        _sut = new ProductsController(_productService.Object, _logger.Object, _cacheService.Object);
        _sut.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
    }

    [Fact]
    public async Task GetAllProducts_NoQuery_ReturnsList()
    {
        var products = new List<ProductDto> { new(Guid.NewGuid()) { SKU = "SKU1", Name = "Item" } };
        _cacheService.Setup(c => c.GetStateAsync<IEnumerable<ProductDto>>("all_products"))
            .ReturnsAsync((IEnumerable<ProductDto>?)null);
        _productService.Setup(s => s.GetAllProductsAsync()).ReturnsAsync(products);

        var result = await _sut.GetAllProducts(new QuerySpec());

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(products);
    }

    [Fact]
    public async Task GetProductById_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        _cacheService.Setup(c => c.GetStateAsync<ProductDto>($"Product-{id}")).ReturnsAsync((ProductDto?)null);
        _productService.Setup(s => s.GetProductByIdAsync(id)).ReturnsAsync((ProductDto?)null);

        var result = await _sut.GetProductById(id);

        result.Result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task GetProductById_CacheHit_ReturnsProduct()
    {
        var id = Guid.NewGuid();
        var product = new ProductDto(id) { Name = "Cached" };
        _cacheService.Setup(c => c.GetStateAsync<ProductDto>($"Product-{id}")).ReturnsAsync(product);

        var result = await _sut.GetProductById(id);

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(product);
    }

    [Fact]
    public async Task ExportToXlsx_ReturnsFile()
    {
        var products = new List<ProductDto> { new(Guid.NewGuid()) { SKU = "A", Name = "A" } };
        _cacheService.Setup(c => c.GetStateAsync<IEnumerable<ProductDto>>("all_products")).ReturnsAsync(products);

        var result = await _sut.ExportToXlsx();

        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task ExportToPdf_ReturnsFile()
    {
        var products = new List<ProductDto> { new(Guid.NewGuid()) { SKU = "A", Name = "A" } };
        _cacheService.Setup(c => c.GetStateAsync<IEnumerable<ProductDto>>("all_products")).ReturnsAsync(products);

        var result = await _sut.ExportToPdf();

        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task GetAllProductsPaginated_ReturnsOk()
    {
        var page = new PaginatedResult<ProductDto>(
            new List<ProductDto> { new(Guid.NewGuid()) { SKU = "P1", Name = "One" } },
            1, 10, 1);
        _productService.Setup(s => s.GetAllProductsPaginatedAsync(1, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);

        var result = await _sut.GetAllProductsPaginated(1, 10);

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(page);
    }

    [Fact]
    public async Task Search_ReturnsOk()
    {
        var page = new PaginatedResult<ProductDto>([], 1, 10, 0);
        _productService.Setup(s => s.QueryProductsAsync(It.IsAny<ISpecification<Product>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);

        var result = await _sut.Search(new QuerySpec());

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(page);
    }

    [Fact]
    public async Task GetProductBySku_Found_ReturnsOk()
    {
        var product = new ProductDto(Guid.NewGuid()) { SKU = "SKU-1", Name = "Item" };
        _cacheService.Setup(c => c.GetStateAsync<ProductDto>("Product-SKU-SKU-1")).ReturnsAsync((ProductDto?)null);
        _productService.Setup(s => s.GetProductBySkuAsync("SKU-1", It.IsAny<CancellationToken>())).ReturnsAsync(product);
        _cacheService.Setup(c => c.SaveStateAsync("Product-SKU-SKU-1", product, It.IsAny<TimeSpan?>())).Returns(Task.CompletedTask);

        var result = await _sut.GetProductBySku("SKU-1");

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(product);
    }

    [Fact]
    public async Task GetProductBySku_NotFound_Returns404()
    {
        _cacheService.Setup(c => c.GetStateAsync<ProductDto>("Product-SKU-missing")).ReturnsAsync((ProductDto?)null);
        _productService.Setup(s => s.GetProductBySkuAsync("missing", It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProductDto?)null);

        var result = await _sut.GetProductBySku("missing");

        result.Result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task GetProductByName_Found_ReturnsOk()
    {
        var product = new ProductDto(Guid.NewGuid()) { Name = "Widget" };
        _cacheService.Setup(c => c.GetStateAsync<ProductDto>("Product-Name-Widget")).ReturnsAsync((ProductDto?)null);
        _productService.Setup(s => s.GetProductByNameAsync("Widget", It.IsAny<CancellationToken>())).ReturnsAsync(product);
        _cacheService.Setup(c => c.SaveStateAsync("Product-Name-Widget", product, It.IsAny<TimeSpan?>())).Returns(Task.CompletedTask);

        var result = await _sut.GetProductByName("Widget");

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(product);
    }

    [Fact]
    public async Task GetLowStockProducts_ReturnsOk()
    {
        var products = new List<ProductDto> { new(Guid.NewGuid()) { Name = "Low" } };
        _cacheService.Setup(c => c.GetStateAsync<IEnumerable<ProductDto>>("low_stock_products"))
            .ReturnsAsync((IEnumerable<ProductDto>?)null);
        _productService.Setup(s => s.GetLowStockProductsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(products);
        _cacheService.Setup(c => c.SaveStateAsync("low_stock_products", products, It.IsAny<TimeSpan?>())).Returns(Task.CompletedTask);

        var result = await _sut.GetLowStockProducts();

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(products);
    }

    [Fact]
    public async Task CreateProduct_Success_ReturnsCreated()
    {
        var dto = new CreateUpdateProductDto("SKU-NEW", "New Product", "desc", 10m, 5, 1);
        var created = new ProductDto(Guid.NewGuid()) { SKU = dto.SKU, Name = dto.Name };
        _productService.Setup(s => s.CreateProductAsync(dto)).ReturnsAsync(created);
        _cacheService.Setup(c => c.RemoveStateAsync(It.IsAny<string>())).Returns(Task.CompletedTask);

        var result = await _sut.CreateProduct(dto);

        result.Result.Should().BeOfType<CreatedAtActionResult>().Which.Value.Should().Be(created);
    }

    [Fact]
    public async Task CreateProduct_Conflict_ReturnsConflict()
    {
        var dto = new CreateUpdateProductDto("SKU-DUP", "Dup");
        _productService.Setup(s => s.CreateProductAsync(dto))
            .ThrowsAsync(new InvalidOperationException("SKU exists"));

        var result = await _sut.CreateProduct(dto);

        result.Result.Should().BeOfType<ConflictObjectResult>();
    }

    [Fact]
    public async Task UpdateProduct_Success_ReturnsOk()
    {
        var id = Guid.NewGuid();
        var dto = new CreateUpdateProductDto("SKU-1", "Updated");
        var updated = new ProductDto(id) { SKU = dto.SKU, Name = dto.Name };
        _productService.Setup(s => s.UpdateProductAsync(id, dto)).ReturnsAsync(updated);
        _cacheService.Setup(c => c.RemoveStateAsync(It.IsAny<string>())).Returns(Task.CompletedTask);

        var result = await _sut.UpdateProduct(id, dto);

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(updated);
    }

    [Fact]
    public async Task UpdateProduct_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        var dto = new CreateUpdateProductDto("SKU-1", "Missing");
        _productService.Setup(s => s.UpdateProductAsync(id, dto))
            .ThrowsAsync(new KeyNotFoundException("not found"));

        var result = await _sut.UpdateProduct(id, dto);

        result.Result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task DeleteProduct_Success_ReturnsNoContent()
    {
        var id = Guid.NewGuid();
        _productService.Setup(s => s.DeleteProductAsync(id)).Returns(Task.CompletedTask);
        _cacheService.Setup(c => c.RemoveStateAsync(It.IsAny<string>())).Returns(Task.CompletedTask);

        var result = await _sut.DeleteProduct(id);

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task DeleteProduct_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        _productService.Setup(s => s.DeleteProductAsync(id))
            .ThrowsAsync(new KeyNotFoundException("not found"));

        var result = await _sut.DeleteProduct(id);

        result.Should().BeOfType<NotFoundObjectResult>();
    }
}