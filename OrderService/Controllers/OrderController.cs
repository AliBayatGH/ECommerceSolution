using Microsoft.AspNetCore.Mvc;
using OrderService.Data;
using OrderService.Models;
using StackExchange.Redis;
using System.Text.Json;

namespace OrderService.Controllers;

[ApiController]
[Route("api/orders")]
public class OrderController : ControllerBase
{
    private readonly IConnectionMultiplexer _redis;
    private readonly OrderDbContext _context;
    private readonly ILogger<OrderController> _logger;

    public OrderController(IConnectionMultiplexer redis, OrderDbContext context, ILogger<OrderController> logger)
    {
        _redis = redis;
        _context = context;
        _logger = logger;
    }

    [HttpPost("place")]
    public async Task<IActionResult> PlaceOrder([FromBody] OrderModel model)
    {
        var db = _redis.GetDatabase();
        var stockKey = $"product:stock:{model.ProductId}";
        var stockValue = await db.StringGetAsync(stockKey);

        if (!stockValue.HasValue || int.Parse(stockValue) < model.Quantity)
        {
            _logger.LogWarning("Insufficient stock for ProductId: {ProductId}", model.ProductId);
            return BadRequest("Insufficient stock.");
        }

        model.OrderId = Guid.NewGuid().ToString();
        model.Timestamp = DateTime.UtcNow;

        var order = new Data.Order
        {
            OrderId = model.OrderId,
            ProductId = model.ProductId,
            Quantity = model.Quantity,
            Timestamp = model.Timestamp,
            Status = "Pending"
        };
        _context.Orders.Add(order);
        await _context.SaveChangesAsync();

        var subscriber = _redis.GetSubscriber();
        string message = JsonSerializer.Serialize(model);
        await subscriber.PublishAsync("order-placed", message);

        return Ok(new { model.OrderId, Message = "Order placed and event published." });
    }
}