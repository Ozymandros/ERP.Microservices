using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyApp.Inventory.Application.Contracts.DTOs;
using MyApp.Inventory.Application.Contracts.Services;
using MyApp.Shared.Domain.Permissions;
using MyApp.Shared.Infrastructure.Export;

namespace MyApp.Inventory.API.Controllers
{
    /// <summary>API controller for warehouse stock query and availability operations in the Inventory service.</summary>
    [ApiController]
    [Authorize]
    [Route("api/inventory/warehouse-stocks")]
    public class WarehouseStocksController : ControllerBase
    {
        private readonly IWarehouseStockService _warehouseStockService;
        private readonly ILogger<WarehouseStocksController> _logger;

        /// <summary>Initialises a new instance of <see cref="WarehouseStocksController"/>.</summary>
        /// Initializes a new instance of the WarehouseStocksController class.
        /// <param name="warehouseStockService">The warehouse Stock Service.</param>
        /// <param name="logger">The logger.</param>
        public WarehouseStocksController(IWarehouseStockService warehouseStockService, ILogger<WarehouseStocksController> logger)
        {
            _warehouseStockService = warehouseStockService;
            _logger = logger;
        }

        /// <summary>
        /// Export all warehouse stocks as XLSX
        /// </summary>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        [HttpGet("export-xlsx")]
        [HasPermission("Inventory", "Read")]
        [Produces("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
        [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
        public async Task<IActionResult> ExportToXlsx(CancellationToken cancellationToken)
        {
            try
            {
                var stocks = await _warehouseStockService.GetAllWarehouseStocksAsync(cancellationToken);
                var bytes = stocks.ExportToXlsx();
                return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "WarehouseStocks.xlsx");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting warehouse stocks to XLSX");
                return StatusCode(500, new { message = "An error occurred exporting stocks" });
            }
        }

        /// <summary>
        /// Export all warehouse stocks as PDF
        /// </summary>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        [HttpGet("export-pdf")]
        [HasPermission("Inventory", "Read")]
        [Produces("application/pdf")]
        [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
        public async Task<IActionResult> ExportToPdf(CancellationToken cancellationToken)
        {
            try
            {
                var stocks = await _warehouseStockService.GetAllWarehouseStocksAsync(cancellationToken);
                var bytes = stocks.ExportToPdf();
                return File(bytes, "application/pdf", "WarehouseStocks.pdf");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting warehouse stocks to PDF");
                return StatusCode(500, new { message = "An error occurred exporting stocks" });
            }
        }

        /// <summary>
        /// Get all warehouse stocks
        /// </summary>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        [HttpGet]
        [HasPermission("Inventory", "Read")]
        [ProducesResponseType(typeof(IEnumerable<WarehouseStockDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
        {
            var stocks = await _warehouseStockService.GetAllWarehouseStocksAsync(cancellationToken);
            return Ok(stocks);
        }

        /// <summary>
        /// Get stock record for a specific product in a specific warehouse - Requires Inventory.Read permission
        /// </summary>
        /// <param name="productId">The product Id.</param>
        /// <param name="warehouseId">The warehouse Id.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        [HttpGet("by-product-warehouse/{productId}/{warehouseId}")]
        [HasPermission("Inventory", "Read")]
        [ProducesResponseType(typeof(WarehouseStockDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetByProductAndWarehouse(Guid productId, Guid warehouseId, CancellationToken cancellationToken)
        {
            var stock = await _warehouseStockService.GetByProductAndWarehouseAsync(productId, warehouseId, cancellationToken);
            if (stock == null)
            {
                return NotFound(new { message = $"No stock found for product {productId} in warehouse {warehouseId}" });
            }
            return Ok(stock);
        }

        /// <summary>
        /// Get all stock records for a product across all warehouses - Requires Inventory.Read permission
        /// </summary>
        /// <param name="productId">The product Id.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        [HttpGet("product/{productId}")]
        [HasPermission("Inventory", "Read")]
        [ProducesResponseType(typeof(List<WarehouseStockDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetByProduct(Guid productId, CancellationToken cancellationToken)
        {
            var stocks = await _warehouseStockService.GetByProductIdAsync(productId, cancellationToken);
            return Ok(stocks);
        }

        /// <summary>
        /// Get all stock records held in a specific warehouse - Requires Inventory.Read permission
        /// </summary>
        /// <param name="warehouseId">The warehouse Id.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        [HttpGet("warehouse/{warehouseId}")]
        [HasPermission("Inventory", "Read")]
        [ProducesResponseType(typeof(List<WarehouseStockDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetByWarehouse(Guid warehouseId, CancellationToken cancellationToken)
        {
            var stocks = await _warehouseStockService.GetByWarehouseIdAsync(warehouseId, cancellationToken);
            return Ok(stocks);
        }

        /// <summary>
        /// Get aggregated stock availability for a product across all warehouses - Requires Inventory.Read permission
        /// </summary>
        /// <param name="productId">The product Id.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        [HttpGet("availability/{productId}")]
        [HasPermission("Inventory", "Read")]
        [ProducesResponseType(typeof(StockAvailabilityDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetProductAvailability(Guid productId, CancellationToken cancellationToken)
        {
            var availability = await _warehouseStockService.GetProductAvailabilityAsync(productId, cancellationToken);
            if (availability == null)
            {
                return NotFound(new { message = $"Product {productId} not found" });
            }
            return Ok(availability);
        }

        /// <summary>
        /// Get all warehouse stock records whose available quantity is at or below the product reorder level - Requires Inventory.Read permission
        /// </summary>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        [HttpGet("low-stock")]
        [HasPermission("Inventory", "Read")]
        [ProducesResponseType(typeof(List<WarehouseStockDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetLowStock(CancellationToken cancellationToken)
        {
            var lowStocks = await _warehouseStockService.GetLowStockAsync(cancellationToken);
            return Ok(lowStocks);
        }
    }
}
