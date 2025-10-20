using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrderService.Data;
using OrderService.Models;
using StackExchange.Redis;
using System.Text.Json;

namespace OrderService.Controllers;

[ApiController]
[Route("api/orders")]
[Authorize]
public class OrderController : ControllerBase
{
    private readonly IConnectionMultiplexer _redis;
    private readonly OrderDbContext _context; 
    private readonly ILogger<OrderController> _logger;
    private readonly IAuthorizationService _authorizationService;
    public OrderController(IConnectionMultiplexer redis, OrderDbContext context, ILogger<OrderController> logger, IAuthorizationService authorizationService)
    {
        _redis = redis;
        _context = context;
        _logger = logger;
        _authorizationService = authorizationService;
    }

    [HttpPost("place")]
    public async Task<IActionResult> PlaceOrder([FromBody] OrderModel model)
    {

        var authResult = await _authorizationService.AuthorizeAsync(
                        User,
                        null,
                        new AuthorizationPolicyBuilder()
                            .RequireClaim("scope", "order.read")
                            .Build());

        if (!authResult.Succeeded)
            return Forbid();

        var db = _redis.GetDatabase();
        var lockKey = $"lock:product:{model.ProductId}";
        var lockValue = Guid.NewGuid().ToString();
        var lockTimeout = TimeSpan.FromSeconds(10); // قفل حداکثر 10 ثانیه نگه داشته می‌شود

        try
        {
            // تلاش برای گرفتن قفل
            // قفل توزیع‌شده: از SETNX (دستور StringSetAsync با When.NotExists) برای گرفتن قفل روی ProductId استفاده شده است
            // مدیریت قفل: قفل با یک lockValue منحصربه‌فرد و TTL (10 ثانیه) تنظیم می‌شود تا از Deadlock جلوگیری شود.
            bool acquiredLock = await db.StringSetAsync(lockKey, lockValue, lockTimeout, When.NotExists);
            if (!acquiredLock)
            {
                _logger.LogWarning("Could not acquire lock for ProductId: {ProductId}", model.ProductId);
                return StatusCode(429, "Too many requests, please try again later.");
            }

            // بررسی موجودی از کش Redis
            var stockKey = $"product:stock:{model.ProductId}";
            var stockValue = await db.StringGetAsync(stockKey); //کاهش اتمیک موجودی: از StringDecrementAsync برای کاهش موجودی در کش استفاده شده تا عملیات اتمیک باشد.

            if (!stockValue.HasValue || int.Parse(stockValue) < model.Quantity)
            {
                _logger.LogWarning("Insufficient stock for ProductId: {ProductId}", model.ProductId);
                return BadRequest("Insufficient stock.");
            }

            // کاهش موجودی در کش به‌صورت اتمیک
            var newStock = await db.StringDecrementAsync(stockKey, model.Quantity);
            if (newStock < 0)
            {
                // اگر موجودی منفی شد، آن را به حالت قبل برگردانید
                await db.StringIncrementAsync(stockKey, model.Quantity);
                _logger.LogWarning("Stock became negative for ProductId: {ProductId}", model.ProductId);
                return BadRequest("Insufficient stock.");
            }

            // افزودن اطلاعات اضافی به مدل
            model.OrderId = Guid.NewGuid().ToString();
            model.Timestamp = DateTime.UtcNow;

            // ذخیره سفارش در دیتابیس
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

            // انتشار رویداد
            var subscriber = _redis.GetSubscriber();
            string message = JsonSerializer.Serialize(model);
            await subscriber.PublishAsync("order-placed", message);

            return Ok(new { model.OrderId, Message = "Order placed and event published." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing order for ProductId: {ProductId}", model.ProductId);
            return StatusCode(500, "An error occurred while processing the order.");
        }
        finally
        {
            // آزاد کردن قفل (فقط اگر قفل متعلق به این درخواست باشد)
            if (await db.StringGetAsync(lockKey) == lockValue)
            {
                await db.KeyDeleteAsync(lockKey);
            }
        }
    }
}