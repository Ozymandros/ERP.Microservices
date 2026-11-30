using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using Moq;
using MyApp.Crm.API.Controllers;
using MyApp.Crm.Application.Contracts.DTOs;
using MyApp.Crm.Application.Contracts.Services;
using MyApp.Crm.Domain.Opportunities;
using MyApp.Shared.Domain.Pagination;
using MyApp.Shared.Domain.Specifications;
using Xunit;

namespace MyApp.Crm.API.Tests.Controllers;

public class OpportunitiesControllerTests
{
    private readonly Mock<IOpportunityService> _service = new();
    private readonly Mock<ILogger<OpportunitiesController>> _logger = new();
    private readonly OpportunitiesController _sut;

    public OpportunitiesControllerTests()
    {
        _sut = new OpportunitiesController(_service.Object, _logger.Object);
        _sut.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
    }

    private static OpportunityDto Sample() =>
        new(Guid.NewGuid(), Guid.NewGuid(), null, "Deal", "Prospect", 0.5m, 1000m, null, null, null, "owner", DateTime.UtcNow, null);

    [Fact]
    public async Task GetAll_ReturnsList()
    {
        _service.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Sample()]);

        var result = await _sut.GetAll(new QuerySpec(), CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task GetAll_WithQuery_Queries()
    {
        _sut.Request.Query = new QueryCollection(new Dictionary<string, StringValues> { { "page", "1" } });
        _service.Setup(s => s.QueryAsync(It.IsAny<OpportunityQuerySpec>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginatedResult<OpportunityDto>([], 1, 10, 0));

        await _sut.GetAll(new QuerySpec(), CancellationToken.None);

        _service.Verify(s => s.QueryAsync(It.IsAny<OpportunityQuerySpec>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetById_NotFound()
    {
        var id = Guid.NewGuid();
        _service.Setup(s => s.GetByIdAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync((OpportunityDto?)null);

        var result = await _sut.GetById(id, CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task GetById_Found_ReturnsOk()
    {
        var opp = Sample();
        _service.Setup(s => s.GetByIdAsync(opp.Id, It.IsAny<CancellationToken>())).ReturnsAsync(opp);

        var result = await _sut.GetById(opp.Id, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(opp);
    }

    [Fact]
    public async Task MoveStage_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        var dto = new MoveOpportunityStageDto("Negotiation");
        _service.Setup(s => s.MoveStageAsync(id, dto, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new KeyNotFoundException("missing"));

        var result = await _sut.MoveStage(id, dto, CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task MoveStage_InvalidStage_Returns400()
    {
        var id = Guid.NewGuid();
        var dto = new MoveOpportunityStageDto("Nope");
        _service.Setup(s => s.MoveStageAsync(id, dto, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ArgumentException("bad stage"));

        var result = await _sut.MoveStage(id, dto, CancellationToken.None);

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task MarkWon_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        var request = new MarkOpportunityWonRequest(null, false, null);
        _service.Setup(s => s.MarkWonAsync(id, request, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new KeyNotFoundException("missing"));

        var result = await _sut.MarkWon(id, request, CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task MarkWon_Conflict_ReturnsConflict()
    {
        var id = Guid.NewGuid();
        var request = new MarkOpportunityWonRequest(null, false, null);
        _service.Setup(s => s.MarkWonAsync(id, request, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("already won"));

        var result = await _sut.MarkWon(id, request, CancellationToken.None);

        result.Should().BeOfType<ConflictObjectResult>();
    }

    [Fact]
    public async Task MarkWon_ArgumentException_Returns400()
    {
        var id = Guid.NewGuid();
        var request = new MarkOpportunityWonRequest(null, true, null);
        _service.Setup(s => s.MarkWonAsync(id, request, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ArgumentException("quote required"));

        var result = await _sut.MarkWon(id, request, CancellationToken.None);

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task UpdateForecast_Conflict_ReturnsConflict()
    {
        var id = Guid.NewGuid();
        var dto = new UpdateOpportunityForecastDto(0.5m, null, null);
        _service.Setup(s => s.UpdateForecastAsync(id, dto, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("closed"));

        var result = await _sut.UpdateForecast(id, dto, CancellationToken.None);

        result.Should().BeOfType<ConflictObjectResult>();
    }

    [Fact]
    public async Task AddLine_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        var dto = new CreateOpportunityLineDto("Item", 1m, 10m);
        _service.Setup(s => s.AddLineAsync(id, dto, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new KeyNotFoundException("missing"));

        var result = await _sut.AddLine(id, dto, CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task UpdateLine_Conflict_ReturnsConflict()
    {
        var id = Guid.NewGuid();
        var lineId = Guid.NewGuid();
        var dto = new UpdateOpportunityLineDto("Updated", 1m, 50m);
        _service.Setup(s => s.UpdateLineAsync(id, lineId, dto, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("closed"));

        var result = await _sut.UpdateLine(id, lineId, dto, CancellationToken.None);

        result.Should().BeOfType<ConflictObjectResult>();
    }

    [Fact]
    public async Task MarkLost_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        var dto = new MarkOpportunityLostDto("Budget");
        _service.Setup(s => s.MarkLostAsync(id, dto, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new KeyNotFoundException("missing"));

        var result = await _sut.MarkLost(id, dto, CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task Create_Returns201()
    {
        var dto = new CreateOpportunityDto(Guid.NewGuid(), "Deal", "owner", null);
        var created = Sample();
        _service.Setup(s => s.CreateAsync(dto, It.IsAny<CancellationToken>())).ReturnsAsync(created);

        var result = await _sut.Create(dto, CancellationToken.None);

        result.Should().BeOfType<CreatedAtActionResult>();
    }

    [Fact]
    public async Task MarkWon_ReturnsOk()
    {
        var id = Guid.NewGuid();
        var request = new MarkOpportunityWonRequest(null, false, null);
        _service.Setup(s => s.MarkWonAsync(id, request, It.IsAny<CancellationToken>())).ReturnsAsync(Sample());

        var result = await _sut.MarkWon(id, request, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task GetForecast_WithoutOwner_ReturnsBadRequest()
    {
        var result = await _sut.GetForecast(null, null, null, CancellationToken.None);

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task GetForecast_WithOwner_ReturnsOk()
    {
        var summary = new ForecastSummaryDto("owner", null, null, 0, 0m, 0m, []);
        _service.Setup(s => s.GetForecastSummaryAsync("owner", null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(summary);

        var result = await _sut.GetForecast("owner", null, null, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(summary);
    }

    [Fact]
    public async Task UpdateForecast_ReturnsOk()
    {
        var id = Guid.NewGuid();
        var dto = new UpdateOpportunityForecastDto(0.8m, 5000m, null);
        _service.Setup(s => s.UpdateForecastAsync(id, dto, It.IsAny<CancellationToken>())).ReturnsAsync(Sample());

        var result = await _sut.UpdateForecast(id, dto, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task UpdateForecast_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        var dto = new UpdateOpportunityForecastDto(0.5m, null, null);
        _service.Setup(s => s.UpdateForecastAsync(id, dto, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new KeyNotFoundException("missing"));

        var result = await _sut.UpdateForecast(id, dto, CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task MoveStage_ReturnsOk()
    {
        var id = Guid.NewGuid();
        var dto = new MoveOpportunityStageDto("Negotiation");
        _service.Setup(s => s.MoveStageAsync(id, dto, It.IsAny<CancellationToken>())).ReturnsAsync(Sample());

        var result = await _sut.MoveStage(id, dto, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task MarkLost_ReturnsOk()
    {
        var id = Guid.NewGuid();
        var dto = new MarkOpportunityLostDto("Budget");
        _service.Setup(s => s.MarkLostAsync(id, dto, It.IsAny<CancellationToken>())).ReturnsAsync(Sample());

        var result = await _sut.MarkLost(id, dto, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task MarkLost_Conflict_ReturnsConflict()
    {
        var id = Guid.NewGuid();
        var dto = new MarkOpportunityLostDto("Budget");
        _service.Setup(s => s.MarkLostAsync(id, dto, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("already closed"));

        var result = await _sut.MarkLost(id, dto, CancellationToken.None);

        result.Should().BeOfType<ConflictObjectResult>();
    }

    [Fact]
    public async Task AddLine_ReturnsCreated()
    {
        var id = Guid.NewGuid();
        var dto = new CreateOpportunityLineDto("Item", 2m, 100m);
        var line = new OpportunityLineDto(Guid.NewGuid(), id, null, null, "Item", 2m, 100m, 0m, 200m, DateTime.UtcNow, null);
        _service.Setup(s => s.AddLineAsync(id, dto, It.IsAny<CancellationToken>())).ReturnsAsync(line);

        var result = await _sut.AddLine(id, dto, CancellationToken.None);

        result.Should().BeOfType<CreatedAtActionResult>();
    }

    [Fact]
    public async Task UpdateLine_ReturnsOk()
    {
        var id = Guid.NewGuid();
        var lineId = Guid.NewGuid();
        var dto = new UpdateOpportunityLineDto("Updated", 1m, 50m);
        var line = new OpportunityLineDto(lineId, id, null, null, "Updated", 1m, 50m, 0m, 50m, DateTime.UtcNow, null);
        _service.Setup(s => s.UpdateLineAsync(id, lineId, dto, It.IsAny<CancellationToken>())).ReturnsAsync(line);

        var result = await _sut.UpdateLine(id, lineId, dto, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task RemoveLine_ReturnsNoContent()
    {
        var id = Guid.NewGuid();
        var lineId = Guid.NewGuid();
        _service.Setup(s => s.RemoveLineAsync(id, lineId, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var result = await _sut.RemoveLine(id, lineId, CancellationToken.None);

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task RemoveLine_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        var lineId = Guid.NewGuid();
        _service.Setup(s => s.RemoveLineAsync(id, lineId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new KeyNotFoundException("missing"));

        var result = await _sut.RemoveLine(id, lineId, CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>();
    }
}