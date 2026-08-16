namespace ShopSphere.Domain.Enums;

/// <summary>Order lifecycle. No real fulfillment integration — Shipped/Cancelled are set by Admin actions for demo purposes.</summary>
public enum OrderStatus
{
    Pending = 0,
    Paid = 1,
    Shipped = 2,
    Cancelled = 3
}
