namespace ShopSphere.Domain.Enums;

/// <summary>Simulated payment outcome — no real payment gateway integration. Set synchronously at checkout.</summary>
public enum PaymentStatus
{
    Pending = 0,
    Succeeded = 1,
    Failed = 2
}
