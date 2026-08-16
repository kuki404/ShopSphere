using System.ComponentModel.DataAnnotations;
using ShopSphere.Domain.Enums;

namespace ShopSphere.Application.Dtos;

public record CheckoutRequest(
    [Required, MaxLength(200)] string ShippingName,
    [Required, MaxLength(300)] string ShippingAddressLine,
    [Required, MaxLength(100)] string ShippingCity,
    [Required, MaxLength(20)] string ShippingPostalCode,
    [Required, MaxLength(100)] string ShippingCountry);

public record OrderItemDto(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity, decimal LineTotal);

public record OrderDto(
    Guid Id,
    string OrderNumber,
    OrderStatus Status,
    PaymentStatus PaymentStatus,
    decimal TotalAmount,
    DateTime CreatedAtUtc,
    string ShippingName,
    string ShippingAddressLine,
    string ShippingCity,
    string ShippingPostalCode,
    string ShippingCountry,
    IReadOnlyList<OrderItemDto> Items);

public record OrderSummaryDto(Guid Id, string OrderNumber, OrderStatus Status, PaymentStatus PaymentStatus, decimal TotalAmount, DateTime CreatedAtUtc);

/// <summary>Returned when checkout fails because live stock could not cover the cart — distinct from a generic validation failure so the Web client can show a clear "review your cart" state.</summary>
public record StockConflictItem(Guid ProductId, string ProductName, int Requested, int Available);
