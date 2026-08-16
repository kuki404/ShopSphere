using System.ComponentModel.DataAnnotations;

namespace ShopSphere.Application.Dtos;

public record CartItemDto(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity, int AvailableStock, bool IsActive);

public record CartDto(Guid Id, IReadOnlyList<CartItemDto> Items, decimal Total);

public record AddCartItemRequest([Required] Guid ProductId, [Range(1, 999)] int Quantity);

public record UpdateCartItemRequest([Range(1, 999)] int Quantity);
