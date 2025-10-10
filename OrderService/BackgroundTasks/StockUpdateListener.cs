using CatalogService.Models;
using StackExchange.Redis;
using System.Text.Json;

namespace OrderService.BackgroundTasks;

public class StockUpdateListener : BackgroundService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<StockUpdateListener> _logger;

    public StockUpdateListener(IConnectionMultiplexer redis, ILogger<StockUpdateListener> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var subscriber = _redis.GetSubscriber();

        await subscriber.SubscribeAsync("stock-updated", async (channel, message) =>
        {
            _logger.LogInformation("Received stock-updated event: {Message}", message);

            try
            {
                var stockUpdate = JsonSerializer.Deserialize<StockUpdateModel>(message.ToString());
                var db = _redis.GetDatabase();
                var stockKey = $"product:stock:{stockUpdate.ProductId}";
                await db.StringSetAsync(stockKey, stockUpdate.Stock.ToString());

                _logger.LogInformation("Updated cache for ProductId: {ProductId}, Stock: {Stock}", stockUpdate.ProductId, stockUpdate.Stock);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing stock-updated event");
            }
        });

        _logger.LogInformation("StockUpdateListener is listening for stock-updated events.");
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}