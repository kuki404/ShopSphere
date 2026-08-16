using ShopSphere.Domain.Enums;

namespace ShopSphere.Domain.Common;

public static class EnumExtensions
{
    public static string ToDisplayText(this OrderStatus status) => status switch
    {
        OrderStatus.Pending => "Pending",
        OrderStatus.Paid => "Paid",
        OrderStatus.Shipped => "Shipped",
        OrderStatus.Cancelled => "Cancelled",
        _ => status.ToString()
    };

    public static string ToDisplayText(this PaymentStatus status) => status switch
    {
        PaymentStatus.Pending => "Pending",
        PaymentStatus.Succeeded => "Succeeded",
        PaymentStatus.Failed => "Failed",
        _ => status.ToString()
    };
}
