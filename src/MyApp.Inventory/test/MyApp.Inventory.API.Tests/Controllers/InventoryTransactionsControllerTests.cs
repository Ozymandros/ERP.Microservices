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

public class InventoryTransactionsControllerTests
{
    private readonly Mock<IInventoryTransactionService> _transactionService = new();
    private readonly Mock<ICacheService> _cacheService = new();
    private readonly Mock<ILogger<InventoryTransactionsController>> _logger = new();
    private readonly InventoryTransactionsController _sut;

    public InventoryTransactionsControllerTests()
    {
        _sut = new InventoryTransactionsController(_transactionService.Object, _logger.Object, _cacheService.Object);
        _sut.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
    }

  private static InventoryTransactionDto SampleTxn(Guid? id = null) =>
        new(id ?? Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 5, TransactionType.Adjustment, DateTime.UtcNow);

    [Fact]
    public async Task GetAllTransactions_ReturnsList()
    {
        var txns = new List<InventoryTransactionDto> { SampleTxn() };
        _transactionService.Setup(s => s.GetAllTransactionsAsync()).ReturnsAsync(txns);

        var result = await _sut.GetAllTransactions();

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeSameAs(txns);
    }

    [Fact]
    public async Task GetTransactionById_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        _transactionService.Setup(s => s.GetTransactionByIdAsync(id)).ReturnsAsync((InventoryTransactionDto?)null);

        var result = await _sut.GetTransactionById(id);

        result.Result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task GetTransactionById_Found_ReturnsTransaction()
    {
        var txn = SampleTxn();
        _transactionService.Setup(s => s.GetTransactionByIdAsync(txn.Id)).ReturnsAsync(txn);

        var result = await _sut.GetTransactionById(txn.Id);

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(txn);
    }

    [Fact]
    public async Task ExportToXlsx_ReturnsFile()
    {
        _transactionService.Setup(s => s.GetAllTransactionsAsync())
            .ReturnsAsync(new List<InventoryTransactionDto> { SampleTxn() });

        var result = await _sut.ExportToXlsx();

        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task ExportToPdf_ReturnsFile()
    {
        _transactionService.Setup(s => s.GetAllTransactionsAsync())
            .ReturnsAsync(new List<InventoryTransactionDto> { SampleTxn() });

        var result = await _sut.ExportToPdf();

        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task GetAllTransactionsPaginated_ReturnsOk()
    {
        var page = new PaginatedResult<InventoryTransactionDto>(new[] { SampleTxn() }, 1, 10, 1);
        _transactionService.Setup(s => s.GetAllTransactionsPaginatedAsync(1, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);

        var result = await _sut.GetAllTransactionsPaginated(1, 10);

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(page);
    }

    [Fact]
    public async Task Search_ReturnsOk()
    {
        var page = new PaginatedResult<InventoryTransactionDto>([], 1, 10, 0);
        _transactionService.Setup(s => s.QueryTransactionsAsync(It.IsAny<ISpecification<InventoryTransaction>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);

        var result = await _sut.Search(new QuerySpec());

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(page);
    }

    [Fact]
    public async Task GetTransactionByReferenceNumber_Found_ReturnsOk()
    {
        var txn = SampleTxn() with { ReferenceNumber = "REF-1" };
        _cacheService.Setup(c => c.GetStateAsync<InventoryTransactionDto>("Transaction-Reference-REF-1"))
            .ReturnsAsync((InventoryTransactionDto?)null);
        _transactionService.Setup(s => s.GetTransactionByReferenceNumberAsync("REF-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(txn);
        _cacheService.Setup(c => c.SaveStateAsync("Transaction-Reference-REF-1", txn, It.IsAny<TimeSpan?>()))
            .Returns(Task.CompletedTask);

        var result = await _sut.GetTransactionByReferenceNumber("REF-1");

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(txn);
    }

    [Fact]
    public async Task GetTransactionByReferenceNumber_NotFound_Returns404()
    {
        _cacheService.Setup(c => c.GetStateAsync<InventoryTransactionDto>("Transaction-Reference-missing"))
            .ReturnsAsync((InventoryTransactionDto?)null);
        _transactionService.Setup(s => s.GetTransactionByReferenceNumberAsync("missing", It.IsAny<CancellationToken>()))
            .ReturnsAsync((InventoryTransactionDto?)null);

        var result = await _sut.GetTransactionByReferenceNumber("missing");

        result.Result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task GetTransactionsByProductId_ReturnsOk()
    {
        var productId = Guid.NewGuid();
        var txns = new List<InventoryTransactionDto> { SampleTxn() };
        _transactionService.Setup(s => s.GetTransactionsByProductIdAsync(productId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(txns);

        var result = await _sut.GetTransactionsByProductId(productId);

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(txns);
    }

    [Fact]
    public async Task GetTransactionsByWarehouseId_ReturnsOk()
    {
        var warehouseId = Guid.NewGuid();
        var txns = new List<InventoryTransactionDto> { SampleTxn() };
        _transactionService.Setup(s => s.GetTransactionsByWarehouseIdAsync(warehouseId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(txns);

        var result = await _sut.GetTransactionsByWarehouseId(warehouseId);

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(txns);
    }

    [Fact]
    public async Task GetTransactionsByType_Valid_ReturnsOk()
    {
        var txns = new List<InventoryTransactionDto> { SampleTxn() };
        _transactionService.Setup(s => s.GetTransactionsByTypeAsync(TransactionType.Adjustment, It.IsAny<CancellationToken>()))
            .ReturnsAsync(txns);

        var result = await _sut.GetTransactionsByType("Adjustment");

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(txns);
    }

    [Fact]
    public async Task GetTransactionsByType_Invalid_ReturnsBadRequest()
    {
        var result = await _sut.GetTransactionsByType("Nope");

        result.Result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task CreateTransaction_Success_ReturnsCreated()
    {
        var dto = new CreateUpdateInventoryTransactionDto(Guid.NewGuid(), Guid.NewGuid(), 5, TransactionType.Inbound, DateTime.UtcNow);
        var created = SampleTxn();
        _transactionService.Setup(s => s.CreateTransactionAsync(dto)).ReturnsAsync(created);

        var result = await _sut.CreateTransaction(dto);

        result.Result.Should().BeOfType<CreatedAtActionResult>().Which.Value.Should().Be(created);
    }

    [Fact]
    public async Task CreateTransaction_NotFound_Returns404()
    {
        var dto = new CreateUpdateInventoryTransactionDto(Guid.NewGuid(), Guid.NewGuid(), 5, TransactionType.Inbound, DateTime.UtcNow);
        _transactionService.Setup(s => s.CreateTransactionAsync(dto))
            .ThrowsAsync(new KeyNotFoundException("product missing"));

        var result = await _sut.CreateTransaction(dto);

        result.Result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task UpdateTransaction_Success_ReturnsOk()
    {
        var id = Guid.NewGuid();
        var dto = new CreateUpdateInventoryTransactionDto(Guid.NewGuid(), Guid.NewGuid(), 3, TransactionType.Outbound, DateTime.UtcNow);
        var updated = SampleTxn(id);
        _transactionService.Setup(s => s.UpdateTransactionAsync(id, dto)).ReturnsAsync(updated);

        var result = await _sut.UpdateTransaction(id, dto);

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(updated);
    }

    [Fact]
    public async Task DeleteTransaction_Success_ReturnsNoContent()
    {
        var id = Guid.NewGuid();
        _transactionService.Setup(s => s.DeleteTransactionAsync(id)).Returns(Task.CompletedTask);

        var result = await _sut.DeleteTransaction(id);

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task DeleteTransaction_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        _transactionService.Setup(s => s.DeleteTransactionAsync(id))
            .ThrowsAsync(new KeyNotFoundException("missing"));

        var result = await _sut.DeleteTransaction(id);

        result.Should().BeOfType<NotFoundObjectResult>();
    }
}