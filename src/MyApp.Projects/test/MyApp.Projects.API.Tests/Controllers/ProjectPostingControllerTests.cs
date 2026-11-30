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

public class ProjectPostingControllerTests
{
    private readonly Mock<IProjectPostingService> _service = new();
    private readonly ProjectPostingController _sut;

    public ProjectPostingControllerTests()
    {
        _sut = new ProjectPostingController(_service.Object, new Mock<ICacheService>().Object, new Mock<ILogger<ProjectPostingController>>().Object);
        _sut.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
    }

    [Fact]
    public async Task ExportLedgerToXlsx_ReturnsFile()
    {
        var projectId = Guid.NewGuid();
        _service.Setup(s => s.GetLedgerEntriesAsync(projectId, null, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var result = await _sut.ExportLedgerToXlsx(projectId);
        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task GetLedgerEntries_ReturnsOk()
    {
        var projectId = Guid.NewGuid();
        _service.Setup(s => s.GetLedgerEntriesAsync(projectId, null, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var result = await _sut.GetLedgerEntries(projectId, null);
        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task PostUsage_ReturnsOk()
    {
        var projectId = Guid.NewGuid();
        var dto = new PostUsageDto { ProjectTaskId = Guid.NewGuid(), ResourceId = Guid.NewGuid(), Quantity = 1, UnitCostLcy = 10m };
        _service.Setup(s => s.PostUsageAsync(projectId, dto, It.IsAny<CancellationToken>())).ReturnsAsync(new ProjectLedgerEntryDto(Guid.NewGuid()));
        var result = await _sut.PostUsage(projectId, dto);
        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task ExportLedgerToPdf_ReturnsFile()
    {
        var projectId = Guid.NewGuid();
        _service.Setup(s => s.GetLedgerEntriesAsync(projectId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ProjectLedgerEntryDto(Guid.NewGuid()) { Description = "Usage", Quantity = 1 }]);
        var result = await _sut.ExportLedgerToPdf(projectId);
        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task GetLedgerEntries_WithTaskId_CallsServiceWithTaskId()
    {
        var projectId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        _service.Setup(s => s.GetLedgerEntriesAsync(projectId, taskId, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var result = await _sut.GetLedgerEntries(projectId, taskId);

        result.Should().BeOfType<OkObjectResult>();
        _service.Verify(s => s.GetLedgerEntriesAsync(projectId, taskId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateItemConsumption_ReturnsOk()
    {
        var projectId = Guid.NewGuid();
        var dto = new CreateItemConsumptionDto
        {
            WarehouseId = Guid.NewGuid(),
            Lines = [new ItemConsumptionLineDto { PlanningLineId = Guid.NewGuid(), Quantity = 1 }]
        };
        _service.Setup(s => s.CreateItemConsumptionAsync(projectId, dto, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ConsumptionOrderDto(Guid.NewGuid()));

        var result = await _sut.CreateItemConsumption(projectId, dto);

        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task GetConsumptionOrders_ReturnsOk()
    {
        var projectId = Guid.NewGuid();
        _service.Setup(s => s.GetConsumptionOrdersAsync(projectId, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var result = await _sut.GetConsumptionOrders(projectId);

        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task RequestInvoice_ReturnsAccepted()
    {
        var projectId = Guid.NewGuid();
        var dto = new CreateInvoiceRequestDto { TaxRate = 21m };
        _service.Setup(s => s.RequestInvoiceAsync(projectId, dto, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InvoiceRequestDto(Guid.NewGuid()));

        var result = await _sut.RequestInvoice(projectId, dto);

        result.Should().BeOfType<AcceptedResult>();
    }

    [Fact]
    public async Task GetInvoiceRequests_ReturnsOk()
    {
        var projectId = Guid.NewGuid();
        _service.Setup(s => s.GetInvoiceRequestsAsync(projectId, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var result = await _sut.GetInvoiceRequests(projectId);

        result.Should().BeOfType<OkObjectResult>();
    }
}