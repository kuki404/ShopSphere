namespace ShopSphere.Domain.Entities;

/// <summary>
/// A purchased line item. ProductNameSnapshot/UnitPriceSnapshot are captured at order time and
/// never joined back to the live Product — so a later price change or rename never retroactively
/// alters a historical order's total or receipt.
/// </summary>
public class OrderItem
{
    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid ProductId { get; private set; }
    public string ProductNameSnapshot { get; private set; } = string.Empty;
    public decimal UnitPriceSnapshot { get; private set; }
    public int Quantity { get; private set; }

    public decimal LineTotal => UnitPriceSnapshot * Quantity;

    private OrderItem()
    {
        // EF Core materialization constructor.
    }

    public static OrderItem Create(Guid orderId, Guid productId, string productNameSnapshot, decimal unitPriceSnapshot, int quantity) => new()
    {
        Id = Guid.NewGuid(),
        OrderId = orderId,
        ProductId = productId,
        ProductNameSnapshot = productNameSnapshot,
        UnitPriceSnapshot = unitPriceSnapshot,
        Quantity = quantity
    };
}
