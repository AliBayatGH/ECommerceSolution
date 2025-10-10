namespace CatalogService.Models;

public class StockUpdateModel
{
    public int ProductId { get; set; }
    public int Stock { get; set; }
    public DateTime Timestamp { get; set; }
}
