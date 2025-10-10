using CatalogService.Data;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/catalog")]
public class CatalogController : ControllerBase
{
    private readonly CatalogDbContext _context;

    public CatalogController(CatalogDbContext context)
    {
        _context = context;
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
        if (product == null) return NotFound();

        product.Stock += quantity;
        if (product.Stock < 0)
        {
            return BadRequest("Stock cannot be negative.");
        }

        await _context.SaveChangesAsync();
        return Ok();
    }
}