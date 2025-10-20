using CatalogService.Data;
using CatalogService.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StackExchange.Redis;
using System.Text.Json;

[ApiController]
[Route("api/catalog")]
[Authorize(Roles = "Catalog.Process")]
public class CatalogController : ControllerBase
{
    private readonly CatalogDbContext _context;
    private readonly IConnectionMultiplexer _redis;

    public CatalogController(CatalogDbContext context, IConnectionMultiplexer redis)
    {
        _context = context;
        _redis = redis;
    }

    [HttpGet("check-stock")]
    public async Task<IActionResult> CheckStock([FromQuery] int productId, [FromQuery] int quantity)
    {
        var product = await _context.Products.FindAsync(productId);
        if (product == null || product.Stock < quantity)
        {
            return BadRequest("Insufficient stock.");
        }
        return Ok();
    }

    [HttpPost("restock")]
    public async Task<IActionResult> RestockProduct([FromQuery] int productId, [FromQuery] int quantity)
    {
        var product = await _context.Products.FindAsync(productId);
        if (product == null)
        {
            return NotFound("Product not found.");
        }

        product.Stock += quantity;
        if (product.Stock < 0)
        {
            return BadRequest("Stock cannot be negative.");
        }

        await _context.SaveChangesAsync();

        // انتشار رویداد stock-updated
        var subscriber = _redis.GetSubscriber();
        var stockUpdate = new StockUpdateModel
        {
            ProductId = product.Id,
            Stock = product.Stock,
            Timestamp = DateTime.UtcNow
        };
        await subscriber.PublishAsync("stock-updated", JsonSerializer.Serialize(stockUpdate));

        return Ok();
    }
}