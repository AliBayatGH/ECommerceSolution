using Microsoft.EntityFrameworkCore;

namespace OrderService.Data;

public class OrderDbContext : DbContext
{
    public OrderDbContext(DbContextOptions<OrderDbContext> options) : base(options) { }
    public DbSet<Order> Orders { get; set; }
    public DbSet<Outbox> Outbox { get; set; }
}

public class Order
{
    public string OrderId { get; set; }
    public int ProductId { get; set; }
    public int Quantity { get; set; }
    public DateTime Timestamp { get; set; }
    public string Status { get; set; } //  Pending, Completed, Cancelled
}

public class Outbox
{
    public Guid Id { get; set; }
    public string EventType { get; set; } // نوع رویداد (مثلاً order-placed)
    public string Payload { get; set; } // محتوای رویداد (JSON)
    public DateTime CreatedAt { get; set; }
    public bool IsProcessed { get; set; } // وضعیت پردازش رویداد
}