using Microsoft.EntityFrameworkCore;
using OrderService.Data;
using StackExchange.Redis;

namespace OrderService.BackgroundTasks;

public class OutboxProcessor : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<OutboxProcessor> _logger;

    public OutboxProcessor(IServiceProvider serviceProvider, ILogger<OutboxProcessor> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using (var scope = _serviceProvider.CreateScope())
                {
                    var context = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
                    var redis = scope.ServiceProvider.GetRequiredService<IConnectionMultiplexer>();
                    var subscriber = redis.GetSubscriber();

                    // دریافت رویدادهای پردازش‌نشده
                    var unprocessedEvents = await context.Outbox
                        .Where(e => !e.IsProcessed)
                        .Take(100) // محدود کردن تعداد رویدادها برای جلوگیری از بار زیاد
                        .ToListAsync(stoppingToken);

                    foreach (var outboxEvent in unprocessedEvents)
                    {
                        try
                        {
                            // انتشار رویداد به Redis
                            await subscriber.PublishAsync(outboxEvent.EventType, outboxEvent.Payload);

                            // علامت‌گذاری رویداد به‌عنوان پردازش‌شده
                            outboxEvent.IsProcessed = true;
                            await context.SaveChangesAsync(stoppingToken);

                            _logger.LogInformation("Published event {EventId} of type {EventType}", outboxEvent.Id, outboxEvent.EventType);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "Failed to process outbox event {EventId}", outboxEvent.Id);
                            // می‌توانید اینجا منطق Retry یا مدیریت خطا اضافه کنید
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in OutboxProcessor");
            }

            // انتظار برای چرخه بعدی (مثلاً هر 5 ثانیه)
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }
}
