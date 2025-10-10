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
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly OrderDbContext _context;
    private readonly string _catalogServiceUrl;

    public OrderController(IConnectionMultiplexer redis, IHttpClientFactory httpClientFactory, OrderDbContext context, IConfiguration configuration)
    {
        _redis = redis;
        _httpClientFactory = httpClientFactory;
        _context = context;
        _catalogServiceUrl = configuration["CatalogService:BaseUrl"] ?? throw new ArgumentNullException("CatalogService:BaseUrl is not configured.");
    }

    [HttpPost("place")]
    public async Task<IActionResult> PlaceOrder([FromBody] OrderModel model)
    {
        var httpClient = _httpClientFactory.CreateClient();
        var response = await httpClient.GetAsync($"{_catalogServiceUrl}/api/catalog/check-stock?productId={model.ProductId}&quantity={model.Quantity}");

        if (!response.IsSuccessStatusCode)
        {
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