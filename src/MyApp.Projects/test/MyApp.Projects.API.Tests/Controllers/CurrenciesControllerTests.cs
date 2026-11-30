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

public class CurrenciesControllerTests
{
    private readonly Mock<ICurrencyService> _service = new();
    private readonly Mock<ICacheService> _cache = new();
    private readonly CurrenciesController _sut;

    public CurrenciesControllerTests()
    {
        _service.SetupGet(s => s.LocalCurrency).Returns("EUR");
        _sut = new CurrenciesController(_service.Object, _cache.Object, new Mock<ILogger<CurrenciesController>>().Object);
        _sut.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
    }

    [Fact]
    public async Task ExportToPdf_ReturnsFile()
    {
        _service.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var result = await _sut.ExportToPdf();
        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task ExportToXlsx_ReturnsFile()
    {
        _service.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var result = await _sut.ExportToXlsx();
        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task GetAll_ReturnsOk()
    {
        _service.Setup(s => s.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var result = await _sut.GetAll();
        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task GetByCode_NotFound()
    {
        _service.Setup(s => s.GetByCodeAsync("XX", It.IsAny<CancellationToken>())).ReturnsAsync((CurrencyDto?)null);
        var result = await _sut.GetByCode("XX");
        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task GetRate_ReturnsOk()
    {
        _service.Setup(s => s.GetRateAsync("USD", It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(0.92m);

        var result = await _sut.GetRate("USD", new DateTime(2026, 3, 1));

        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Create_ReturnsCreated()
    {
        var dto = new CreateUpdateCurrencyDto { Code = "GBP", Description = "Pound" };
        var created = new CurrencyDto(Guid.NewGuid()) { Code = "GBP", Description = "Pound" };
        _service.Setup(s => s.CreateAsync(dto, It.IsAny<CancellationToken>())).ReturnsAsync(created);

        var result = await _sut.Create(dto);

        result.Should().BeOfType<CreatedAtActionResult>().Which.Value.Should().Be(created);
    }

    [Fact]
    public async Task Update_ReturnsOk()
    {
        var dto = new CreateUpdateCurrencyDto { Code = "USD", Description = "US Dollar" };
        var updated = new CurrencyDto(Guid.NewGuid()) { Code = "USD", Description = "US Dollar" };
        _service.Setup(s => s.UpdateAsync("USD", dto, It.IsAny<CancellationToken>())).ReturnsAsync(updated);

        var result = await _sut.Update("USD", dto);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(updated);
    }

    [Fact]
    public async Task Delete_ReturnsNoContent()
    {
        _service.Setup(s => s.DeleteAsync("USD", It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var result = await _sut.Delete("USD");

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task AddExchangeRate_ReturnsOk()
    {
        var dto = new CreateExchangeRateDto { StartingDate = new DateTime(2026, 1, 1), RateToLocal = 0.9m };
        var rate = new ExchangeRateDto(Guid.NewGuid()) { RateToLocal = 0.9m, StartingDate = dto.StartingDate };
        _service.Setup(s => s.AddExchangeRateAsync("USD", dto, It.IsAny<CancellationToken>())).ReturnsAsync(rate);

        var result = await _sut.AddExchangeRate("USD", dto);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(rate);
    }

    [Fact]
    public async Task DeleteExchangeRate_ReturnsNoContent()
    {
        var rateId = Guid.NewGuid();
        _service.Setup(s => s.DeleteExchangeRateAsync("USD", rateId, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var result = await _sut.DeleteExchangeRate("USD", rateId);

        result.Should().BeOfType<NoContentResult>();
    }
}