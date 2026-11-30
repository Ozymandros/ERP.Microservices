using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using Moq;
using MyApp.Purchasing.API.Controllers;
using MyApp.Purchasing.Application.Contracts.DTOs;
using MyApp.Purchasing.Application.Contracts.Services;
using MyApp.Purchasing.Domain.Specifications;
using MyApp.Shared.Domain.Caching;
using MyApp.Shared.Domain.Pagination;
using MyApp.Shared.Domain.Specifications;
using Xunit;

namespace MyApp.Purchasing.API.Tests.Controllers;

public class SuppliersControllerTests
{
    private readonly Mock<ISupplierService> _service = new();
    private readonly Mock<ICacheService> _cache = new();
    private readonly Mock<ILogger<SuppliersController>> _logger = new();
    private readonly SuppliersController _sut;

    public SuppliersControllerTests()
    {
        _sut = new SuppliersController(_service.Object, _cache.Object, _logger.Object);
        _sut.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
    }

    private static SupplierDto Sample() => new(Guid.NewGuid()) { Name = "Supp", Email = "s@v.com" };

    [Fact]
    public async Task ExportToXlsx_CacheHit_ReturnsFile()
    {
        _cache.Setup(c => c.GetStateAsync<IEnumerable<SupplierDto>>("all_suppliers")).ReturnsAsync([Sample()]);
        var result = await _sut.ExportToXlsx();
        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task ExportToPdf_CacheMiss_CallsService()
    {
        _cache.Setup(c => c.GetStateAsync<IEnumerable<SupplierDto>>("all_suppliers")).ReturnsAsync((IEnumerable<SupplierDto>?)null);
        _service.Setup(s => s.GetAllSuppliersAsync()).ReturnsAsync([Sample()]);
        var result = await _sut.ExportToPdf();
        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task GetAllSuppliers_CacheHit()
    {
        var list = new List<SupplierDto> { Sample() };
        _cache.Setup(c => c.GetStateAsync<IEnumerable<SupplierDto>>("all_suppliers")).ReturnsAsync(list);
        var result = await _sut.GetAllSuppliers(new QuerySpec());
        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task GetAllSuppliers_WithQuery_Queries()
    {
        _sut.Request.Query = new QueryCollection(new Dictionary<string, StringValues> { { "SearchTerm", "a" } });
        _service.Setup(s => s.QuerySuppliersAsync(It.IsAny<SupplierQuerySpec>()))
            .ReturnsAsync(new PaginatedResult<SupplierDto>([], 1, 10, 0));
        await _sut.GetAllSuppliers(new QuerySpec());
        _service.Verify(s => s.QuerySuppliersAsync(It.IsAny<SupplierQuerySpec>()), Times.Once);
    }

    [Fact]
    public async Task GetSupplierById_NotFound()
    {
        var id = Guid.NewGuid();
        _cache.Setup(c => c.GetStateAsync<SupplierDto>(It.IsAny<string>())).ReturnsAsync((SupplierDto?)null);
        _service.Setup(s => s.GetSupplierByIdAsync(id)).ReturnsAsync((SupplierDto?)null);
        var result = await _sut.GetSupplierById(id);
        result.Result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task GetSupplierById_CacheHit_ReturnsOk()
    {
        var supplier = Sample();
        _cache.Setup(c => c.GetStateAsync<SupplierDto>("Supplier-" + supplier.Id)).ReturnsAsync(supplier);

        var result = await _sut.GetSupplierById(supplier.Id);

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(supplier);
        _service.Verify(s => s.GetSupplierByIdAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task GetSupplierById_CacheMiss_Found_ReturnsOk()
    {
        var supplier = Sample();
        _cache.Setup(c => c.GetStateAsync<SupplierDto>("Supplier-" + supplier.Id)).ReturnsAsync((SupplierDto?)null);
        _service.Setup(s => s.GetSupplierByIdAsync(supplier.Id)).ReturnsAsync(supplier);
        _cache.Setup(c => c.SaveStateAsync("Supplier-" + supplier.Id, supplier, It.IsAny<TimeSpan?>())).Returns(Task.CompletedTask);

        var result = await _sut.GetSupplierById(supplier.Id);

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(supplier);
        _cache.Verify(c => c.SaveStateAsync("Supplier-" + supplier.Id, supplier, It.IsAny<TimeSpan?>()), Times.Once);
    }

    [Fact]
    public async Task CreateSupplier_Returns201()
    {
        var dto = new CreateUpdateSupplierDto("Supp", "Contact", "s@v.com");
        var created = Sample();
        _service.Setup(s => s.CreateSupplierAsync(dto)).ReturnsAsync(created);
        _cache.Setup(c => c.RemoveStateAsync("all_suppliers")).Returns(Task.CompletedTask);
        var result = await _sut.CreateSupplier(dto);
        result.Result.Should().BeOfType<CreatedAtActionResult>();
    }

    [Fact]
    public async Task GetSupplierByEmail_Found_ReturnsOk()
    {
        var supplier = Sample();
        _service.Setup(s => s.GetSupplierByEmailAsync("s@v.com")).ReturnsAsync(supplier);

        var result = await _sut.GetSupplierByEmail("s@v.com");

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(supplier);
    }

    [Fact]
    public async Task GetSupplierByEmail_NotFound_Returns404()
    {
        _service.Setup(s => s.GetSupplierByEmailAsync("missing@v.com")).ReturnsAsync((SupplierDto?)null);

        var result = await _sut.GetSupplierByEmail("missing@v.com");

        result.Result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task GetSupplierByName_Found_ReturnsOk()
    {
        var supplier = Sample();
        _service.Setup(s => s.GetSupplierByNameAsync("Supp")).ReturnsAsync(supplier);

        var result = await _sut.GetSupplierByName("Supp");

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(supplier);
    }

    [Fact]
    public async Task GetSupplierByName_NotFound_Returns404()
    {
        _service.Setup(s => s.GetSupplierByNameAsync("Missing")).ReturnsAsync((SupplierDto?)null);

        var result = await _sut.GetSupplierByName("Missing");

        result.Result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task SearchSuppliersByName_ReturnsOk()
    {
        var list = new List<SupplierDto> { Sample() };
        _service.Setup(s => s.GetSuppliersByNameAsync("Sup")).ReturnsAsync(list);

        var result = await _sut.SearchSuppliersByName("Sup");

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(list);
    }

    [Fact]
    public async Task AdvancedSearch_ReturnsOk()
    {
        var page = new PaginatedResult<SupplierDto>(new List<SupplierDto> { Sample() }, 1, 10, 1);
        _service.Setup(s => s.QuerySuppliersAsync(It.IsAny<SupplierQuerySpec>())).ReturnsAsync(page);

        var result = await _sut.AdvancedSearch(new QuerySpec());

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(page);
    }

    [Fact]
    public async Task AdvancedSearch_InvalidQuery_Returns400()
    {
        _service.Setup(s => s.QuerySuppliersAsync(It.IsAny<SupplierQuerySpec>()))
            .ThrowsAsync(new ArgumentException("bad"));

        var result = await _sut.AdvancedSearch(new QuerySpec());

        result.Result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task UpdateSupplier_Valid_ReturnsOk()
    {
        var id = Guid.NewGuid();
        var dto = new CreateUpdateSupplierDto("Supp", "Contact", "s@v.com");
        var updated = Sample();
        _service.Setup(s => s.UpdateSupplierAsync(id, dto)).ReturnsAsync(updated);
        _cache.Setup(c => c.RemoveStateAsync(It.IsAny<string>())).Returns(Task.CompletedTask);

        var result = await _sut.UpdateSupplier(id, dto);

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(updated);
    }

    [Fact]
    public async Task UpdateSupplier_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        var dto = new CreateUpdateSupplierDto("Supp", "Contact", "s@v.com");
        _service.Setup(s => s.UpdateSupplierAsync(id, dto)).ThrowsAsync(new KeyNotFoundException("missing"));

        var result = await _sut.UpdateSupplier(id, dto);

        result.Result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task UpdateSupplier_Conflict_Returns409()
    {
        var id = Guid.NewGuid();
        var dto = new CreateUpdateSupplierDto("Supp", "Contact", "s@v.com");
        _service.Setup(s => s.UpdateSupplierAsync(id, dto)).ThrowsAsync(new InvalidOperationException("email taken"));

        var result = await _sut.UpdateSupplier(id, dto);

        result.Result.Should().BeOfType<ConflictObjectResult>();
    }

    [Fact]
    public async Task DeleteSupplier_Valid_ReturnsNoContent()
    {
        var id = Guid.NewGuid();
        _service.Setup(s => s.DeleteSupplierAsync(id)).Returns(Task.CompletedTask);
        _cache.Setup(c => c.RemoveStateAsync(It.IsAny<string>())).Returns(Task.CompletedTask);

        var result = await _sut.DeleteSupplier(id);

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task DeleteSupplier_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        _service.Setup(s => s.DeleteSupplierAsync(id)).ThrowsAsync(new KeyNotFoundException("missing"));

        var result = await _sut.DeleteSupplier(id);

        result.Should().BeOfType<NotFoundObjectResult>();
    }
}