namespace OrderService.Models;

public class OrderModel
{
    public string? OrderId { get; set; }
    public int ProductId { get; set; }
    public int Quantity { get; set; }
    public DateTime Timestamp { get; set; }
}
