using System.Linq.Expressions;
using ShopSphere.Application.Dtos;
using ShopSphere.Domain.Entities;

namespace ShopSphere.Application.Mapping;

public static class OrderProjections
{
    public static readonly Expression<Func<OrderItem, OrderItemDto>> ToOrderItemDto =
        i => new OrderItemDto(i.ProductId, i.ProductNameSnapshot, i.UnitPriceSnapshot, i.Quantity, i.UnitPriceSnapshot * i.Quantity);

    public static readonly Expression<Func<Order, OrderDto>> ToOrderDto =
        o => new OrderDto(
            o.Id,
            o.OrderNumber,
            o.Status,
            o.PaymentStatus,
            o.TotalAmount,
            o.CreatedAtUtc,
            o.ShippingName,
            o.ShippingAddressLine,
            o.ShippingCity,
            o.ShippingPostalCode,
            o.ShippingCountry,
            o.Items.Select(i => new OrderItemDto(i.ProductId, i.ProductNameSnapshot, i.UnitPriceSnapshot, i.Quantity, i.UnitPriceSnapshot * i.Quantity)).ToList());

    public static readonly Expression<Func<Order, OrderSummaryDto>> ToOrderSummaryDto =
        o => new OrderSummaryDto(o.Id, o.OrderNumber, o.Status, o.PaymentStatus, o.TotalAmount, o.CreatedAtUtc);
}
