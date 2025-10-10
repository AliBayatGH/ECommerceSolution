using OrderService.Data;
using OrderService.Models;
using StackExchange.Redis;
using System.Text.Json;

namespace OrderService.BackgroundTasks;

public class OrderEventListener : BackgroundService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<OrderEventListener> _logger;
    private readonly IServiceScopeFactory _scopeFactory; 

    public OrderEventListener(IConnectionMultiplexer redis, ILogger<OrderEventListener> logger, IServiceScopeFactory scopeFactory)
    {
        _redis = redis;
        _logger = logger;
        _scopeFactory = scopeFactory;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var subscriber = _redis.GetSubscriber();

        await subscriber.SubscribeAsync("inventory-update-failed", async (channel, message) =>
        {
            _logger.LogWarning("Received inventory-update-failed event: {Message}", message);

            try
            {
                var order = JsonSerializer.Deserialize<OrderModel>(message.ToString());
                _logger.LogInformation("Order {OrderId} failed due to inventory update failure. Initiating compensation.", order.OrderId);

                using var scope = _scopeFactory.CreateScope();
                var context = scope.ServiceProvider.GetRequiredService<OrderDbContext>();

                var dbOrder = await context.Orders.FindAsync(order.OrderId);
                if (dbOrder != null)
                {
                    dbOrder.Status = "Cancelled";
                    await context.SaveChangesAsync();
                    _logger.LogInformation("Order {OrderId} has been cancelled.", order.OrderId);
                }
                else
                {
                    _logger.LogWarning("Order {OrderId} not found in database.", order.OrderId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing inventory-update-failed event");
            }
        });

        _logger.LogInformation("OrderEventListener is listening for inventory-update-failed events.");
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}