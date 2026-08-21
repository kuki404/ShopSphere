using ShopSphere.Domain.Common;
using ShopSphere.Domain.Enums;
using ShopSphere.Domain.Exceptions;

namespace ShopSphere.Domain.Entities;

/// <summary>
/// A placed order. TotalAmount is computed once at order-creation time from the OrderItem
/// snapshots and stored (never recomputed from live Product prices), so later catalog price
/// changes never retroactively alter a customer's historical receipt.
/// </summary>
public class Order : IAuditable
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string OrderNumber { get; private set; } = string.Empty;
    public OrderStatus Status { get; private set; }
    public PaymentStatus PaymentStatus { get; private set; }
    public decimal TotalAmount { get; private set; }

    public string ShippingName { get; private set; } = string.Empty;
    public string ShippingAddressLine { get; private set; } = string.Empty;
    public string ShippingCity { get; private set; } = string.Empty;
    public string ShippingPostalCode { get; private set; } = string.Empty;
    public string ShippingCountry { get; private set; } = string.Empty;

    public List<OrderItem> Items { get; private set; } = [];

    public DateTime CreatedAtUtc { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public string? CreatedBy { get; set; }

    private Order()
    {
        // EF Core materialization constructor.
    }

    /// <param name="timeProvider">Defaults to the real system clock when omitted (e.g. existing unit tests that don't care about the exact stamp); OrderService passes its injected TimeProvider so the OrderNumber's date segment is testable/controllable.</param>
    public static Order Create(Guid userId, string shippingName, string shippingAddressLine, string shippingCity, string shippingPostalCode, string shippingCountry, TimeProvider? timeProvider = null)
    {
        if (string.IsNullOrWhiteSpace(shippingName) || string.IsNullOrWhiteSpace(shippingAddressLine))
        {
            throw new DomainException("Shipping details are required.");
        }

        var now = (timeProvider ?? TimeProvider.System).GetUtcNow();

        return new Order
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            // Human-friendly, sortable reference distinct from the internal Guid Id.
            OrderNumber = $"SS-{now:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            Status = OrderStatus.Pending,
            PaymentStatus = PaymentStatus.Pending,
            ShippingName = shippingName.Trim(),
            ShippingAddressLine = shippingAddressLine.Trim(),
            ShippingCity = shippingCity.Trim(),
            ShippingPostalCode = shippingPostalCode.Trim(),
            ShippingCountry = shippingCountry.Trim()
        };
    }

    public OrderItem AddItem(Guid productId, string productNameSnapshot, decimal unitPriceSnapshot, int quantity)
    {
        var item = OrderItem.Create(Id, productId, productNameSnapshot, unitPriceSnapshot, quantity);
        Items.Add(item);
        RecalculateTotal();
        return item;
    }

    private void RecalculateTotal() => TotalAmount = Items.Sum(i => i.LineTotal);

    /// <summary>Demo checkout "pays" synchronously — no real payment gateway. Called once, right after items are added, inside the same checkout transaction.</summary>
    public void MarkPaid()
    {
        PaymentStatus = PaymentStatus.Succeeded;
        Status = OrderStatus.Paid;
    }

    public void MarkShipped()
    {
        if (Status != OrderStatus.Paid)
        {
            throw new DomainException("Only a paid order can be marked as shipped.");
        }

        Status = OrderStatus.Shipped;
    }

    public void Cancel()
    {
        if (Status == OrderStatus.Shipped)
        {
            throw new DomainException("A shipped order cannot be cancelled.");
        }

        Status = OrderStatus.Cancelled;
    }
}
